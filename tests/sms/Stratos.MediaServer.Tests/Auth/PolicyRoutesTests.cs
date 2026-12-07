// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Auth;

/// <summary>
/// The policies of AUTH-05.1 and the routes they guard: accounts for the server admin, profiles and PINs for an account
/// admin of the signed-in account, the password for anyone signed in (DECISIONS.md D-16).
/// </summary>
public sealed class PolicyRoutesTests
{
    private const string GuestEmail = "guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2027?";
    private const string GuestAdminPin = "7392";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies the account routes for the server admin: create (201 with Location and no hash), list, get, change, and
    /// delete; and that the server admin cannot delete the last server-admin account (its own).
    /// </summary>
    [Fact]
    public async Task Accounts_ServerAdmin_CreatesListsChangesAndDeletes()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var admin = await running.SignInAsAdminAsync(Cancel);

        // Act
        using var created = await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), StratosJson.Options, Cancel);
        var guest = await created.Content.ReadFromJsonAsync<AccountDto>(StratosJson.Options, Cancel);
        var list = await running.Client.GetFromJsonAsync<PagedResult<AccountDto>>("/api/v1/accounts?page=1&pageSize=10", StratosJson.Options, Cancel);
        using var changed = await running.Client.PutAsJsonAsync($"/api/v1/accounts/{guest!.Id}", new UpdateAccountRequest(true, 2, "HR"), StratosJson.Options, Cancel);
        var afterChange = await changed.Content.ReadFromJsonAsync<AccountDto>(StratosJson.Options, Cancel);
        using var deleteSelf = await running.Client.DeleteAsync($"/api/v1/accounts/{admin.AccountId}", Cancel);
        using var deleteGuest = await running.Client.DeleteAsync($"/api/v1/accounts/{guest.Id}", Cancel);
        using var gone = await running.Client.GetAsync($"/api/v1/accounts/{guest.Id}", Cancel);
        using var badPage = await running.Client.GetAsync("/api/v1/accounts?page=0", Cancel);

        // Assert
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        created.Headers.Location!.OriginalString.Should().Be($"/api/v1/accounts/{guest.Id}");
        guest.IsServerAdmin.Should().BeFalse();
        guest.MaxConcurrentStreams.Should().Be(5);
        list!.TotalItems.Should().Be(2);
        afterChange!.IsHousehold.Should().BeTrue();
        afterChange.MaxConcurrentStreams.Should().Be(2);
        afterChange.RatingCountry.Should().Be("HR");
        deleteSelf.StatusCode.Should().Be(HttpStatusCode.Conflict);
        deleteGuest.StatusCode.Should().Be(HttpStatusCode.NoContent);
        gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
        badPage.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Verifies library access through the API: a guest account starts with no library, the server admin gives it one
    /// (and an unknown library is a 404), and a household account sees all.
    /// </summary>
    [Fact]
    public async Task Libraries_ServerAdmin_SetsAGuestsAccess()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        await using var scope = running.App.Services.CreateAsyncScope();
        var library = Stratos.Core.Libraries.Library.Create(
            Guid.CreateVersion7(), "Filmovi", MediaType.Video, [Stratos.Core.Libraries.LibraryRoot.Create(Guid.CreateVersion7(), Stratos.Sdk.Libraries.StorageKind.Local, "/media/filmovi").Value], "video", new DateTimeOffset(2026, 10, 16, 0, 0, 0, TimeSpan.Zero), content: Stratos.Sdk.Libraries.LibraryContent.Films).Value;
        (await scope.ServiceProvider.GetRequiredService<Stratos.Core.Libraries.ILibraryRepository>().AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        using var created = await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), StratosJson.Options, Cancel);
        var guest = (await created.Content.ReadFromJsonAsync<AccountDto>(StratosJson.Options, Cancel))!;
        using var household = await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest("family@example.test", GuestPassword, "Obitelj", IsHousehold: true), StratosJson.Options, Cancel);

        // Act
        using var given = await running.Client.PutAsJsonAsync($"/api/v1/accounts/{guest.Id}/libraries", new SetLibraryAccessRequest(false, [library.Id]), StratosJson.Options, Cancel);
        using var unknown = await running.Client.PutAsJsonAsync($"/api/v1/accounts/{guest.Id}/libraries", new SetLibraryAccessRequest(false, [Guid.CreateVersion7()]), StratosJson.Options, Cancel);

        // Assert
        guest.HasAllLibraries.Should().BeFalse();
        guest.LibraryIds.Should().BeEmpty();
        (await given.Content.ReadFromJsonAsync<AccountDto>(StratosJson.Options, Cancel))!.LibraryIds.Should().Equal(library.Id);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await household.Content.ReadFromJsonAsync<AccountDto>(StratosJson.Options, Cancel))!.Should().Match<AccountDto>(account => account.HasAllLibraries && account.LibraryIds == null);
    }

    /// <summary>Verifies that an account admin of another account, and a caller without a sign-in, cannot reach the account routes.</summary>
    [Fact]
    public async Task Accounts_NotServerAdmin_IsRefused()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var guest = await CreateAndSignInGuestAsync(running);

        // Act
        using var asGuest = await SendAsync(running, HttpMethod.Get, "/api/v1/accounts", guest.AccessToken);
        using var anonymous = await SendAsync(running, HttpMethod.Get, "/api/v1/accounts", null);

        // Assert
        guest.Role.Should().Be(UserRole.AccountAdmin);
        asGuest.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies the household routes of an account admin: add a kid, set its PIN, rename it, unlock its PIN with the
    /// password, and remove it; and that the kid's own token (a viewer) cannot manage profiles.
    /// </summary>
    [Fact]
    public async Task Profiles_AccountAdmin_ManagesItsHouseholdAndAKidCannot()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var guest = await CreateAndSignInGuestAsync(running);

        // Act
        using var added = await SendAsync(running, HttpMethod.Post, "/api/v1/accounts/me/profiles", guest.AccessToken, new CreateProfileRequest("Mia", IsKid: true));
        var kid = await added.Content.ReadFromJsonAsync<ProfileDto>(StratosJson.Options, Cancel);
        using var pin = await SendAsync(running, HttpMethod.Put, $"/api/v1/accounts/me/profiles/{kid!.Id}/pin", guest.AccessToken, new SetProfilePinRequest("4821"));
        using var renamed = await SendAsync(running, HttpMethod.Put, $"/api/v1/accounts/me/profiles/{kid.Id}", guest.AccessToken, new UpdateProfileRequest("Mia Marija", true, false));
        using var unlocked = await SendAsync(running, HttpMethod.Post, $"/api/v1/accounts/me/profiles/{kid.Id}/pin/unlock", guest.AccessToken, new UnlockProfilePinRequest(GuestPassword));
        using var switched = await SendAsync(running, HttpMethod.Post, "/api/v1/auth/profile", guest.AccessToken, new SwitchProfileRequest(kid.Id, "4821"));
        var asKid = await switched.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel);
        using var kidTries = await SendAsync(running, HttpMethod.Post, "/api/v1/accounts/me/profiles", asKid!.AccessToken, new CreateProfileRequest("Hacker"));
        using var removed = await SendAsync(running, HttpMethod.Delete, $"/api/v1/accounts/me/profiles/{kid.Id}", guest.AccessToken);

        // Assert
        added.StatusCode.Should().Be(HttpStatusCode.Created);
        kid.HasPin.Should().BeFalse();
        pin.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await renamed.Content.ReadFromJsonAsync<ProfileDto>(StratosJson.Options, Cancel))!.Should().Match<ProfileDto>(profile => profile.Name == "Mia Marija" && profile.HasPin);
        unlocked.StatusCode.Should().Be(HttpStatusCode.NoContent);
        asKid.Role.Should().Be(UserRole.Viewer);
        kidTries.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    /// <summary>
    /// Verifies the password route: the right current password changes it (204), every other sign-in of the account ends
    /// at once, the caller's own keeps working, and the new password signs in.
    /// </summary>
    [Fact]
    public async Task Password_Changed_EndsTheOtherSignInsOnly()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var phone = await CreateAndSignInGuestAsync(running);
        var tv = await SignInGuestAsync(running, GuestPassword);
        const string NewPassword = "Crvena-Tresnja-2028%";

        // Act
        using var changed = await SendAsync(running, HttpMethod.Post, "/api/v1/auth/password", phone.AccessToken, new ChangePasswordRequest(GuestPassword, NewPassword));
        using var tvAfter = await SendAsync(running, HttpMethod.Get, "/api/v1/accounts/me", tv.AccessToken);
        using var tvRefresh = await SendAsync(running, HttpMethod.Post, "/api/v1/auth/refresh", null, new RefreshRequest(tv.RefreshToken));
        using var phoneAfter = await SendAsync(running, HttpMethod.Get, "/api/v1/accounts/me", phone.AccessToken);
        var withNew = await SignInGuestAsync(running, NewPassword);

        // Assert
        changed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        tvAfter.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        tvRefresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        phoneAfter.StatusCode.Should().Be(HttpStatusCode.OK);
        withNew.AccessToken.Should().NotBeNullOrEmpty();
    }

    /// <summary>Verifies that deleting an account stops its signed-in devices at once, not when their access tokens expire.</summary>
    [Fact]
    public async Task DeleteAccount_SignedInElsewhere_StopsItsTokensAtOnce()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var guest = await CreateAndSignInGuestAsync(running);

        // Act
        using var deleted = await running.Client.DeleteAsync($"/api/v1/accounts/{guest.AccountId}", Cancel);
        using var after = await SendAsync(running, HttpMethod.Get, "/api/v1/accounts/me", guest.AccessToken);

        // Assert
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        after.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static async Task<TokenResponse> CreateAndSignInGuestAsync(RunningHost running)
    {
        (await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.Created);

        // PROF-12: the guest's admin profile gets a PIN first, so that the account may have a kids profile.
        await using (var scope = running.App.Services.CreateAsyncScope())
        {
            var account = (await scope.ServiceProvider.GetRequiredService<IAccountRepository>().GetByEmailAsync(GuestEmail, Cancel))!;
            (await scope.ServiceProvider.GetRequiredService<SetProfilePinHandler>().HandleAsync(account.Id, account.Profiles[0].Id, GuestAdminPin, Cancel)).IsSuccess.Should().BeTrue();
        }

        return await SignInGuestAsync(running, GuestPassword);
    }

    private static async Task<TokenResponse> SignInGuestAsync(RunningHost running, string password)
    {
        using var response = await SendAsync(running, HttpMethod.Post, "/api/v1/auth/sign-in", null, new SignInRequest(GuestEmail, password, new DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0")));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var signedIn = (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
        if (signedIn.ProfileId is not null)
        {
            return signedIn;
        }

        // The admin profile has a PIN, so the sign-in opens no profile: choose it with the PIN.
        var me = await GetMeAsync(running, signedIn.AccessToken);
        using var chosen = await SendAsync(running, HttpMethod.Post, "/api/v1/auth/profile", signedIn.AccessToken, new SwitchProfileRequest(me.Profiles[0].Id, GuestAdminPin));
        chosen.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await chosen.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
    }

    private static async Task<AccountDto> GetMeAsync(RunningHost running, string accessToken)
    {
        using var response = await SendAsync(running, HttpMethod.Get, "/api/v1/accounts/me", accessToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<AccountDto>(StratosJson.Options, Cancel))!;
    }

    // Sends with an explicit token (or none), never with the admin token set on the shared client.
    private static async Task<HttpResponseMessage> SendAsync(RunningHost running, HttpMethod method, string url, string? accessToken, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: StratosJson.Options);
        }

        request.Headers.Authorization = accessToken is null ? null : new AuthenticationHeaderValue("Bearer", accessToken);
        using var client = running.NewClient();
        return await client.SendAsync(request, Cancel);
    }
}
