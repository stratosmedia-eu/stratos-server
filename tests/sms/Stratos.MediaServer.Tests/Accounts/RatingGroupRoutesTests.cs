// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Libraries;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.RatingGroups;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Accounts;

/// <summary>
/// The rating group routes of PROF-02 (<c>/api/v1/accounts/me/rating-groups</c>): the account admin's own groups, and
/// nothing of any other account.
/// </summary>
public sealed class RatingGroupRoutesTests
{
    private const string GuestEmail = "guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2027?";
    private const string GuestAdminPin = "7392";
    private const string Base = "/api/v1/accounts/me/rating-groups";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies the whole life of a group for an account admin: add (201 with Location and the defaults), list, get, replace,
    /// put a profile in and see it in <c>profileIds</c>, take it out, and remove the group.
    /// </summary>
    [Fact]
    public async Task Groups_AccountAdmin_AddsChangesAssignsAndRemoves()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var guest = await CreateAndSignInGuestAsync(running);
        var library = await AddLibraryAsync(running);
        using var kidAdded = await SendAsync(running, HttpMethod.Post, "/api/v1/accounts/me/profiles", guest.AccessToken, new CreateProfileRequest("Mia", IsKid: true));
        var kid = (await kidAdded.Content.ReadFromJsonAsync<ProfileDto>(StratosJson.Options, Cancel))!;

        // Act
        using var created = await SendAsync(running, HttpMethod.Post, Base, guest.AccessToken, new RatingGroupRequest(" Kids ", 12));
        var group = (await created.Content.ReadFromJsonAsync<RatingGroupDto>(StratosJson.Options, Cancel))!;
        using var replaced = await SendAsync(running, HttpMethod.Put, $"{Base}/{group.Id}", guest.AccessToken, new RatingGroupRequest("Teens", null, UnratedPolicies.Allow, [library.Id]));
        using var assigned = await SendAsync(running, HttpMethod.Put, $"{Base}/{group.Id}/profiles/{kid.Id}", guest.AccessToken);
        using var read = await SendAsync(running, HttpMethod.Get, $"{Base}/{group.Id}", guest.AccessToken);
        var withKid = (await read.Content.ReadFromJsonAsync<RatingGroupDto>(StratosJson.Options, Cancel))!;
        using var list = await SendAsync(running, HttpMethod.Get, Base, guest.AccessToken);
        var listed = (await list.Content.ReadFromJsonAsync<RatingGroupDto[]>(StratosJson.Options, Cancel))!;
        using var unassigned = await SendAsync(running, HttpMethod.Delete, $"{Base}/{group.Id}/profiles/{kid.Id}", guest.AccessToken);
        using var removed = await SendAsync(running, HttpMethod.Delete, $"{Base}/{group.Id}", guest.AccessToken);
        using var gone = await SendAsync(running, HttpMethod.Get, $"{Base}/{group.Id}", guest.AccessToken);

        // Assert
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        created.Headers.Location!.OriginalString.Should().Be($"{Base}/{group.Id}");
        group.Should().BeEquivalentTo(new RatingGroupDto(group.Id, "Kids", UnratedPolicies.Hide, [], [], 12));
        replaced.StatusCode.Should().Be(HttpStatusCode.OK);
        assigned.StatusCode.Should().Be(HttpStatusCode.NoContent);
        withKid.Should().BeEquivalentTo(new RatingGroupDto(group.Id, "Teens", UnratedPolicies.Allow, [library.Id], [kid.Id], null));
        listed.Should().ContainSingle().Which.Id.Should().Be(group.Id);
        unassigned.StatusCode.Should().Be(HttpStatusCode.NoContent);
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Verifies the acceptance of PROF-02: an account admin never reads or changes the groups of another account. The other
    /// account's group is not listed, and get, replace, remove, and assign answer 404 as for a group that does not exist; the
    /// group is unchanged afterwards.
    /// </summary>
    [Fact]
    public async Task Groups_OtherAccount_AreNeverVisibleOrChangeable()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var admin = await running.SignInAsAdminAsync(Cancel);
        var guest = await CreateAndSignInGuestAsync(running);
        using var created = await SendAsync(running, HttpMethod.Post, Base, admin.AccessToken, new RatingGroupRequest("Admin's", 16));
        var adminsGroup = (await created.Content.ReadFromJsonAsync<RatingGroupDto>(StratosJson.Options, Cancel))!;
        using var guestAccount = await SendAsync(running, HttpMethod.Get, "/api/v1/accounts/me", guest.AccessToken);
        var guestProfile = (await guestAccount.Content.ReadFromJsonAsync<AccountDto>(StratosJson.Options, Cancel))!.Profiles[0];
        using var guestsOwn = await SendAsync(running, HttpMethod.Post, Base, guest.AccessToken, new RatingGroupRequest("Guest's", 7));
        var guestsGroup = (await guestsOwn.Content.ReadFromJsonAsync<RatingGroupDto>(StratosJson.Options, Cancel))!;

        // Act
        using var list = await SendAsync(running, HttpMethod.Get, Base, guest.AccessToken);
        var listed = (await list.Content.ReadFromJsonAsync<RatingGroupDto[]>(StratosJson.Options, Cancel))!;
        using var get = await SendAsync(running, HttpMethod.Get, $"{Base}/{adminsGroup.Id}", guest.AccessToken);
        using var put = await SendAsync(running, HttpMethod.Put, $"{Base}/{adminsGroup.Id}", guest.AccessToken, new RatingGroupRequest("Taken over"));
        using var assign = await SendAsync(running, HttpMethod.Put, $"{Base}/{adminsGroup.Id}/profiles/{guestProfile.Id}", guest.AccessToken);
        using var unassign = await SendAsync(running, HttpMethod.Delete, $"{Base}/{adminsGroup.Id}/profiles/{guestProfile.Id}", guest.AccessToken);
        using var delete = await SendAsync(running, HttpMethod.Delete, $"{Base}/{adminsGroup.Id}", guest.AccessToken);
        using var assignToOwn = await SendAsync(running, HttpMethod.Put, $"{Base}/{guestsGroup.Id}/profiles/{admin.ProfileId}", guest.AccessToken);
        using var adminList = await SendAsync(running, HttpMethod.Get, Base, admin.AccessToken);
        var adminListed = (await adminList.Content.ReadFromJsonAsync<RatingGroupDto[]>(StratosJson.Options, Cancel))!;

        // Assert
        listed.Select(each => each.Id).Should().Equal(guestsGroup.Id);
        new[] { get, put, assign, unassign, delete, assignToOwn }.Select(each => each.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.NotFound);
        adminListed.Should().ContainSingle().Which.Should().BeEquivalentTo(new RatingGroupDto(adminsGroup.Id, "Admin's", UnratedPolicies.Hide, [], [], 16));
    }

    /// <summary>Verifies the refusals: a kid's profile (viewer) is 403, no sign-in is 401, and bad values are 400 or 404 for an unknown library.</summary>
    [Fact]
    public async Task Groups_BadCallers_AndBadValues_AreRefused()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var guest = await CreateAndSignInGuestAsync(running);
        using var kidAdded = await SendAsync(running, HttpMethod.Post, "/api/v1/accounts/me/profiles", guest.AccessToken, new CreateProfileRequest("Mia", IsKid: true));
        var kid = (await kidAdded.Content.ReadFromJsonAsync<ProfileDto>(StratosJson.Options, Cancel))!;
        // PROF-12: with a kids profile every profile needs a PIN before it opens.
        using var firstPin = await SendAsync(running, HttpMethod.Put, $"/api/v1/accounts/me/profiles/{kid.Id}/pin/first", guest.AccessToken, new SetProfilePinRequest("4821"));
        firstPin.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var switched = await SendAsync(running, HttpMethod.Post, "/api/v1/auth/profile", guest.AccessToken, new SwitchProfileRequest(kid.Id, "4821"));
        var asKid = (await switched.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;

        // Act
        using var kidLists = await SendAsync(running, HttpMethod.Get, Base, asKid.AccessToken);
        using var anonymous = await SendAsync(running, HttpMethod.Get, Base, null);
        using var noName = await SendAsync(running, HttpMethod.Post, Base, guest.AccessToken, new RatingGroupRequest("  "));
        using var tooOld = await SendAsync(running, HttpMethod.Post, Base, guest.AccessToken, new RatingGroupRequest("Old", 22));
        using var negative = await SendAsync(running, HttpMethod.Post, Base, guest.AccessToken, new RatingGroupRequest("Young", -1));
        using var badPolicy = await SendAsync(running, HttpMethod.Post, Base, guest.AccessToken, new RatingGroupRequest("Maybe", 12, "maybe"));
        using var unknownLibrary = await SendAsync(running, HttpMethod.Post, Base, guest.AccessToken, new RatingGroupRequest("Blocked", 12, null, [Guid.CreateVersion7()]));
        using var unknownProfile = await SendAsync(running, HttpMethod.Put, $"{Base}/{Guid.CreateVersion7()}/profiles/{kid.Id}", guest.AccessToken);

        // Assert
        kidLists.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        new[] { noName, tooOld, negative, badPolicy }.Select(each => each.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.BadRequest);
        unknownLibrary.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknownProfile.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task<Library> AddLibraryAsync(RunningHost running)
    {
        await using var scope = running.App.Services.CreateAsyncScope();
        var library = Library.Create(
            Guid.CreateVersion7(),
            "Filmovi",
            MediaType.Video,
            [LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, "/media/filmovi").Value],
            "video",
            new DateTimeOffset(2026, 10, 28, 0, 0, 0, TimeSpan.Zero),
            content: LibraryContent.Films).Value;
        (await scope.ServiceProvider.GetRequiredService<ILibraryRepository>().AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        return library;
    }

    private static async Task<TokenResponse> CreateAndSignInGuestAsync(RunningHost running)
    {
        (await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.Created);
        // PROF-12: the guest's admin profile gets a PIN first, so that the account may have a kids profile.
        Guid adminProfile;
        await using (var scope = running.App.Services.CreateAsyncScope())
        {
            var account = (await scope.ServiceProvider.GetRequiredService<IAccountRepository>().GetByEmailAsync(GuestEmail, Cancel))!;
            adminProfile = account.Profiles[0].Id;
            (await scope.ServiceProvider.GetRequiredService<SetProfilePinHandler>().HandleAsync(account.Id, adminProfile, GuestAdminPin, Cancel)).IsSuccess.Should().BeTrue();
        }

        using var response = await SendAsync(running, HttpMethod.Post, "/api/v1/auth/sign-in", null, new SignInRequest(GuestEmail, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0")));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var signedIn = (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
        using var chosen = await SendAsync(running, HttpMethod.Post, "/api/v1/auth/profile", signedIn.AccessToken, new SwitchProfileRequest(adminProfile, GuestAdminPin));
        chosen.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await chosen.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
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
