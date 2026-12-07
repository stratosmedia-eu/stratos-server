// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using Stratos.MediaServer.Tests.Identity;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Errors;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Auth;

/// <summary>
/// Choosing the profile on a signed-in device (AUTH-04.4, DECISIONS.md D-16): the profile picker's data, the PIN with
/// its lock, the role that follows the profile, and a refresh that keeps the choice.
/// </summary>
public sealed class ProfileSwitchTests
{
    private const string Email = "ana@example.test";
    private const string Password = "Zelena-Jabuka-2026!";
    private const string KidPin = "4821";
    private const string AdminPin = "7392";
    private static readonly DateTimeOffset _start = new(2026, 10, 16, 18, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies the whole picker flow: with two profiles the sign-in has none and the role is viewer; the picker lists both
    /// with a PIN flag and no hash; the right PIN gives the kid's token, a refresh keeps the kid, and the admin profile
    /// (with its PIN) gives the server-admin role.
    /// </summary>
    [Fact]
    public async Task Switch_RightPinThenRefreshThenAdmin_FollowsTheChosenProfile()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host);
        var (admin, kid) = await AddKidWithPinAsync(running);
        var signedIn = await SignInAsync(running);

        // Act
        var me = await GetMeAsync(running, signedIn.AccessToken);
        var asKid = await SwitchAsync(running, signedIn.AccessToken, new SwitchProfileRequest(kid, KidPin));
        var refreshed = await RefreshAsync(running, signedIn.RefreshToken!);
        var asAdmin = await SwitchAsync(running, refreshed.AccessToken, new SwitchProfileRequest(admin, AdminPin));

        // Assert
        signedIn.ProfileId.Should().BeNull();
        signedIn.Role.Should().Be(UserRole.Viewer);
        me.Profiles.Select(profile => (profile.Name, profile.HasPin, profile.Role)).Should().BeEquivalentTo(
            [("Ana", true, UserRole.ServerAdmin), ("Mia", true, UserRole.Viewer)]);
        asKid.Status.Should().Be(HttpStatusCode.OK);
        asKid.Tokens!.ProfileId.Should().Be(kid);
        asKid.Tokens.Role.Should().Be(UserRole.Viewer);
        asKid.Tokens.RefreshToken.Should().BeNull("the refresh token of the sign-in stays the same");
        refreshed.ProfileId.Should().Be(kid);
        asAdmin.Tokens!.ProfileId.Should().Be(admin);
        asAdmin.Tokens.Role.Should().Be(UserRole.ServerAdmin);
    }

    /// <summary>Verifies the PIN answers through the API: wrong is 401, the fifth wrong in a row is 403 locked, and then even the right PIN is refused.</summary>
    [Fact]
    public async Task Switch_WrongPinFiveTimes_LocksTheProfile()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host);
        var (_, kid) = await AddKidWithPinAsync(running);
        var signedIn = await SignInAsync(running);

        // Act
        var answers = new List<(HttpStatusCode, string?)>();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var wrong = await SwitchAsync(running, signedIn.AccessToken, new SwitchProfileRequest(kid, "0000"));
            answers.Add((wrong.Status, wrong.Code));
        }

        var right = await SwitchAsync(running, signedIn.AccessToken, new SwitchProfileRequest(kid, KidPin));

        // Assert
        answers.Take(4).Should().AllBeEquivalentTo((HttpStatusCode.Unauthorized, "pin.incorrect"));
        answers[4].Should().Be((HttpStatusCode.Forbidden, "pin.locked"));
        (right.Status, right.Code).Should().Be((HttpStatusCode.Forbidden, "pin.locked"));
    }

    /// <summary>Verifies that a profile that does not belong to the signed-in account is answered as not found, and that the picker needs a sign-in.</summary>
    [Fact]
    public async Task Switch_ProfileOfAnotherAccountOrNoToken_IsRefused()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host);
        var signedIn = await SignInAsync(running);
        var foreign = Guid.CreateVersion7();

        // Act
        var other = await SwitchAsync(running, signedIn.AccessToken, new SwitchProfileRequest(foreign));
        using var anonymous = await running.Client.GetAsync("/api/v1/accounts/me", Cancel);

        // Assert
        (other.Status, other.Code).Should().Be((HttpStatusCode.NotFound, "profile.notFound"));
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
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

    // There are no profile routes yet (AUTH-05), so the kid is added with the use cases themselves.
    /// <summary>
    /// Verifies PROF-12 through the API: with a kids profile a profile without a PIN is not opened (409 pin.required), the
    /// first-PIN step sets one without an admin right and refuses a second try, and the profile then opens with it.
    /// </summary>
    [Fact]
    public async Task Switch_ProfileWithoutPinInAccountWithKidsProfile_NeedsAFirstPin()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host);
        await AddKidWithPinAsync(running);
        var plain = await AddPlainProfileAsync(running);
        var signedIn = await SignInAsync(running);
        ((ManualTimeProvider)running.App.Services.GetRequiredService<TimeProvider>()).Advance(TimeSpan.FromSeconds(1));

        // Act
        var refused = await SwitchAsync(running, signedIn.AccessToken, new SwitchProfileRequest(plain));
        using var firstRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/accounts/me/profiles/{plain}/pin/first") { Content = JsonContent.Create(new SetProfilePinRequest(AdminPin), options: StratosJson.Options) };
        firstRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", signedIn.AccessToken);
        using var first = await running.Client.SendAsync(firstRequest, Cancel);
        using var secondRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/accounts/me/profiles/{plain}/pin/first") { Content = JsonContent.Create(new SetProfilePinRequest("1357"), options: StratosJson.Options) };
        secondRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", signedIn.AccessToken);
        using var second = await running.Client.SendAsync(secondRequest, Cancel);
        var opened = await SwitchAsync(running, signedIn.AccessToken, new SwitchProfileRequest(plain, AdminPin));

        // Assert
        refused.Status.Should().Be(HttpStatusCode.Conflict);
        first.StatusCode.Should().Be(HttpStatusCode.NoContent);
        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        opened.Status.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Verifies that a kids profile's token cannot set the first PIN of the adult's profile (403 pin.firstNotAllowed), while the
    /// kid can still set its own.
    /// </summary>
    [Fact]
    public async Task FirstPin_KidsTokenForAnotherProfile_IsForbidden()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartAsync(host);
        var (_, kid) = await AddKidWithPinAsync(running);
        var plain = await AddPlainProfileAsync(running);
        var signedIn = await SignInAsync(running);
        ((ManualTimeProvider)running.App.Services.GetRequiredService<TimeProvider>()).Advance(TimeSpan.FromSeconds(1));
        var asKid = await SwitchAsync(running, signedIn.AccessToken, new SwitchProfileRequest(kid, KidPin));
        asKid.Status.Should().Be(HttpStatusCode.OK);

        // Act
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/accounts/me/profiles/{plain}/pin/first") { Content = JsonContent.Create(new SetProfilePinRequest(AdminPin), options: StratosJson.Options) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", asKid.Tokens!.AccessToken);
        using var response = await running.Client.SendAsync(request, Cancel);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        problem?.Extensions?["code"].GetString().Should().Be("pin.firstNotAllowed");
    }

    private static async Task<Guid> AddPlainProfileAsync(RunningHost running)
    {
        await using var scope = running.App.Services.CreateAsyncScope();
        var account = (await scope.ServiceProvider.GetRequiredService<IAccountRepository>().GetByEmailAsync(Email, Cancel))!;
        var plain = await scope.ServiceProvider.GetRequiredService<CreateProfileHandler>().HandleAsync(account.Id, new CreateProfileRequest("Ivo"), Cancel);
        plain.IsSuccess.Should().BeTrue();
        return plain.Value;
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

    private static async Task<TokenResponse> RefreshAsync(RunningHost running, string refreshToken)
    {
        using var response = await running.Client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(refreshToken), StratosJson.Options, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
    }

    private static async Task<AccountDto> GetMeAsync(RunningHost running, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/accounts/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await running.Client.SendAsync(request, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync(Cancel);
        body.Should().NotContain("hash", "the picker never sees a password or PIN hash");
        return System.Text.Json.JsonSerializer.Deserialize<AccountDto>(body, StratosJson.Options)!;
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
