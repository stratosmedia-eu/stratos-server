// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using Stratos.MediaServer.Tests.Identity;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Errors;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Auth;

/// <summary>
/// "Start in this profile" with a device-bound start token (GAPS #126) through the API: the PIN is checked once, the token
/// then opens the profile on this device's sign-in only, and it ends when the setting is turned off or the PIN changes.
/// </summary>
public sealed class StartProfileTokenTests
{
    private const string Email = "ana@example.test";
    private const string Password = "Zelena-Jabuka-2026!";
    private const string KidPin = "4821";
    private const string AdminPin = "7392";
    private static readonly DateTimeOffset _start = new(2026, 11, 2, 18, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies the whole flow: the right PIN gives a start token (not cached), which opens the kid on this device without
    /// the PIN; another device's sign-in cannot use it; turning the setting off ends it.
    /// </summary>
    [Fact]
    public async Task StartToken_IssuedThenUsedThenCleared_FollowsTheDeviceSignIn()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host);
        var (_, kid) = await AddKidWithPinAsync(running);
        var tv = await SignInAsync(running);
        var phone = await SignInAsync(running);

        // Act
        var wrong = await IssueAsync(running, tv.AccessToken, new StartProfileRequest(kid, "0000"));
        var issued = await IssueAsync(running, tv.AccessToken, new StartProfileRequest(kid, KidPin));
        var started = await SwitchAsync(running, tv.AccessToken, new SwitchProfileRequest(kid, StartToken: issued.Token));
        var elsewhere = await SwitchAsync(running, phone.AccessToken, new SwitchProfileRequest(kid, StartToken: issued.Token));
        using var cleared = await SendAsync(running, HttpMethod.Delete, "/api/v1/auth/start-profile", tv.AccessToken, null);
        var afterClear = await SwitchAsync(running, tv.AccessToken, new SwitchProfileRequest(kid, StartToken: issued.Token));

        // Assert
        (wrong.Status, wrong.Code).Should().Be((HttpStatusCode.Unauthorized, "pin.incorrect"));
        issued.Status.Should().Be(HttpStatusCode.OK);
        issued.CacheControl.Should().Be("no-store");
        issued.Token.Should().NotBeNullOrEmpty();
        started.Status.Should().Be(HttpStatusCode.OK);
        started.Tokens!.ProfileId.Should().Be(kid);
        (elsewhere.Status, elsewhere.Code).Should().Be((HttpStatusCode.Unauthorized, "pin.incorrect"));
        cleared.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (afterClear.Status, afterClear.Code).Should().Be((HttpStatusCode.Unauthorized, "pin.incorrect"));
    }

    /// <summary>Verifies that changing the profile's PIN ends the start token, and that the routes need a sign-in.</summary>
    [Fact]
    public async Task StartToken_PinChangedOrNoSignIn_IsRefused()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host);
        var (_, kid) = await AddKidWithPinAsync(running);
        var tv = await SignInAsync(running);
        var issued = await IssueAsync(running, tv.AccessToken, new StartProfileRequest(kid, KidPin));

        // Act
        await using (var scope = running.App.Services.CreateAsyncScope())
        {
            var account = (await scope.ServiceProvider.GetRequiredService<IAccountRepository>().GetByEmailAsync(Email, Cancel))!;
            (await scope.ServiceProvider.GetRequiredService<SetProfilePinHandler>().HandleAsync(account.Id, kid, "13572468", Cancel)).IsSuccess.Should().BeTrue();
        }

        ((ManualTimeProvider)running.App.Services.GetRequiredService<TimeProvider>()).Advance(TimeSpan.FromSeconds(1));
        var afterChange = await SwitchAsync(running, tv.AccessToken, new SwitchProfileRequest(kid, StartToken: issued.Token));
        using var anonymousPut = await running.Client.PutAsJsonAsync("/api/v1/auth/start-profile", new StartProfileRequest(kid, KidPin), StratosJson.Options, Cancel);
        using var anonymousDelete = await running.Client.DeleteAsync("/api/v1/auth/start-profile", Cancel);

        // Assert
        (afterChange.Status, afterChange.Code).Should().Be((HttpStatusCode.Unauthorized, "pin.incorrect"));
        anonymousPut.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        anonymousDelete.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static async Task<RunningHost> StartAsync(TestHost host)
    {
        host.Builder.Services.AddSingleton<TimeProvider>(new ManualTimeProvider(_start));
        var running = await host.StartAsync(cancellationToken: Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);
        var setup = new SetupAdminRequest(Email, Password, "Ana", "UTC", TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "hr", "hr");
        (await running.Client.PostAsJsonAsync("/api/v1/setup/admin", setup, StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.Created);
        return running;
    }

    private static async Task<(Guid Admin, Guid Kid)> AddKidWithPinAsync(RunningHost running)
    {
        await using var scope = running.App.Services.CreateAsyncScope();
        var account = (await scope.ServiceProvider.GetRequiredService<IAccountRepository>().GetByEmailAsync(Email, Cancel))!;

        // PROF-12: the admin profile needs a PIN before the account can have a kids profile.
        (await scope.ServiceProvider.GetRequiredService<SetProfilePinHandler>().HandleAsync(account.Id, account.Profiles[0].Id, AdminPin, Cancel)).IsSuccess.Should().BeTrue();
        var kid = await scope.ServiceProvider.GetRequiredService<CreateProfileHandler>().HandleAsync(account.Id, new CreateProfileRequest("Mia", IsKid: true), Cancel);
        (await scope.ServiceProvider.GetRequiredService<SetProfilePinHandler>().HandleAsync(account.Id, kid.Value, KidPin, Cancel)).IsSuccess.Should().BeTrue();

        // Setting a PIN ends the profile's earlier tokens to the millisecond (SEC-R4, M1); on the frozen clock a token
        // chosen afterwards would carry the same instant, so time moves on as it does while someone types the PIN.
        ((ManualTimeProvider)running.App.Services.GetRequiredService<TimeProvider>()).Advance(TimeSpan.FromSeconds(1));
        return (account.Profiles[0].Id, kid.Value);
    }

    private static async Task<TokenResponse> SignInAsync(RunningHost running)
    {
        var login = new SignInRequest(Email, Password, new DeviceInfoDto(Guid.CreateVersion7(), "Living room TV", "Stratos Media Player", "0.1.0"));
        using var response = await running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
    }

    private static async Task<HttpResponseMessage> SendAsync(RunningHost running, HttpMethod method, string path, string accessToken, object? body)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: StratosJson.Options);
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await running.Client.SendAsync(request, Cancel);
    }

    private static async Task<(HttpStatusCode Status, string? Token, string? Code, string? CacheControl)> IssueAsync(RunningHost running, string accessToken, StartProfileRequest body)
    {
        using var response = await SendAsync(running, HttpMethod.Put, "/api/v1/auth/start-profile", accessToken, body);
        if (response.StatusCode == HttpStatusCode.OK)
        {
            var answer = await response.Content.ReadFromJsonAsync<StartProfileTokenResponse>(StratosJson.Options, Cancel);
            return (response.StatusCode, answer?.StartToken, null, response.Headers.CacheControl?.ToString());
        }

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);
        return (response.StatusCode, null, problem?.Extensions?["code"].GetString(), null);
    }

    private static async Task<(HttpStatusCode Status, TokenResponse? Tokens, string? Code)> SwitchAsync(RunningHost running, string accessToken, SwitchProfileRequest body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/profile") { Content = JsonContent.Create(body, options: StratosJson.Options) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await running.Client.SendAsync(request, Cancel);
        if (response.StatusCode == HttpStatusCode.OK)
        {
            return (response.StatusCode, await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel), null);
        }

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);
        return (response.StatusCode, null, problem?.Extensions?["code"].GetString());
    }
}
