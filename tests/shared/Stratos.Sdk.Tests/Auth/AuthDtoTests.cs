// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Tests.Auth;

/// <summary>
/// Snapshot tests for the authentication contracts, and checks that secrets stay out of <c>ToString</c>.
/// </summary>
public sealed class AuthDtoTests
{
    private static readonly Guid _accountId = Guid.Parse("0199c1a0-0000-7000-8000-000000000001");
    private static readonly Guid _profileId = Guid.Parse("0199c1a0-0000-7000-8000-000000000002");
    private static readonly Guid _householdProfileId = Guid.Parse("0199c1a0-0000-7000-8000-000000000003");
    private static readonly Guid _deviceId = Guid.Parse("0199c1a0-0000-7000-8000-000000000004");
    private static readonly DateTimeOffset _now = new(2026, 10, 10, 8, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies the wire form of a sign-in request.
    /// </summary>
    [Fact]
    public void Serialize_SignInRequest_MatchesSnapshot()
    {
        // Arrange
        var request = new SignInRequest(
            "parent@example.com",
            "not-a-real-password",
            new DeviceInfoDto(_deviceId, "Living room TV", "Stratos Media Player", "0.1.0"));

        // Assert
        JsonSnapshot.ShouldMatch(request, """
            {
              "email": "parent@example.com",
              "password": "not-a-real-password",
              "device": {
                "deviceId": "0199c1a0-0000-7000-8000-000000000004",
                "name": "Living room TV",
                "client": "Stratos Media Player",
                "clientVersion": "0.1.0"
              }
            }
            """);
    }

    /// <summary>
    /// Verifies the wire form of a token response with a refresh token (native clients).
    /// </summary>
    [Fact]
    public void Serialize_TokenResponseWithRefreshToken_MatchesSnapshot()
    {
        // Arrange
        var response = new TokenResponse(
            "header.payload.signature",
            _now.AddMinutes(15),
            _accountId,
            UserRole.AccountAdmin,
            _profileId,
            "refresh-token-value",
            _now.AddDays(30));

        // Assert
        JsonSnapshot.ShouldMatch(response, """
            {
              "accessToken": "header.payload.signature",
              "expiresAt": "2026-10-10T08:15:00Z",
              "accountId": "0199c1a0-0000-7000-8000-000000000001",
              "role": "accountAdmin",
              "profileId": "0199c1a0-0000-7000-8000-000000000002",
              "refreshToken": "refresh-token-value",
              "refreshTokenExpiresAt": "2026-11-09T08:00:00Z"
            }
            """);
    }

    /// <summary>
    /// Verifies that a token response for a web client (refresh token in a cookie) omits the refresh members.
    /// </summary>
    [Fact]
    public void Serialize_TokenResponseWithoutRefreshToken_OmitsRefreshMembers()
    {
        // Arrange
        var response = new TokenResponse("header.payload.signature", _now.AddMinutes(15), _accountId, UserRole.Viewer, _profileId);

        // Assert
        JsonSnapshot.ShouldMatch(response, """
            {
              "accessToken": "header.payload.signature",
              "expiresAt": "2026-10-10T08:15:00Z",
              "accountId": "0199c1a0-0000-7000-8000-000000000001",
              "role": "viewer",
              "profileId": "0199c1a0-0000-7000-8000-000000000002"
            }
            """);
    }

    /// <summary>
    /// Verifies both forms of a refresh request: with the token (native) and empty (web, cookie).
    /// </summary>
    [Fact]
    public void Serialize_RefreshRequest_MatchesSnapshotWithAndWithoutToken()
    {
        // Assert
        JsonSnapshot.ShouldMatch(new RefreshRequest("refresh-token-value"), """{ "refreshToken": "refresh-token-value" }""");
        JsonSnapshot.ShouldMatch(new RefreshRequest(), "{}");
    }

    /// <summary>
    /// Verifies the wire form of an account with an admin profile and a kid's profile.
    /// </summary>
    [Fact]
    public void Serialize_AccountWithProfiles_MatchesSnapshot()
    {
        // Arrange
        var kidId = Guid.Parse("0199c1a0-0000-7000-8000-000000000005");
        var account = new AccountDto(
            _accountId,
            "parent@example.com",
            true,
            true,
            0,
            true,
            [
                new ProfileDto(_profileId, _accountId, _householdProfileId, "Ana", UserRole.ServerAdmin, true, false, "/api/v1/profiles/avatar/1"),
                new ProfileDto(kidId, _accountId, kidId, "Mia", UserRole.Viewer, false, true),
            ],
            _now);

        // Assert
        JsonSnapshot.ShouldMatch(account, """
            {
              "id": "0199c1a0-0000-7000-8000-000000000001",
              "email": "parent@example.com",
              "isServerAdmin": true,
              "isHousehold": true,
              "maxConcurrentStreams": 0,
              "hasAllLibraries": true,
              "profiles": [
                {
                  "id": "0199c1a0-0000-7000-8000-000000000002",
                  "accountId": "0199c1a0-0000-7000-8000-000000000001",
                  "householdProfileId": "0199c1a0-0000-7000-8000-000000000003",
                  "name": "Ana",
                  "role": "serverAdmin",
                  "hasPin": true,
                  "isKid": false,
                  "avatarUrl": "/api/v1/profiles/avatar/1"
                },
                {
                  "id": "0199c1a0-0000-7000-8000-000000000005",
                  "accountId": "0199c1a0-0000-7000-8000-000000000001",
                  "householdProfileId": "0199c1a0-0000-7000-8000-000000000005",
                  "name": "Mia",
                  "role": "viewer",
                  "hasPin": false,
                  "isKid": true
                }
              ],
              "createdAt": "2026-10-10T08:00:00Z",
              "allowsRemoteSignIn": false,
              "isOwner": false
            }
            """);
    }

    /// <summary>
    /// Verifies the wire form of the account and profile requests: optional values are left out, and a request
    /// that names only what is required can be read back with its defaults.
    /// </summary>
    [Fact]
    public void Serialize_AccountAndProfileRequests_MatchSnapshots()
    {
        // Assert
        JsonSnapshot.ShouldMatch(new CreateAccountRequest("marko@example.com", "a-password", "Marko", true, 3, "HR", "hr"), """
            {
              "email": "marko@example.com",
              "password": "a-password",
              "profileName": "Marko",
              "isHousehold": true,
              "maxConcurrentStreams": 3,
              "ratingCountry": "HR",
              "language": "hr"
            }
            """);
        JsonSnapshot.ShouldMatch(new UpdateAccountRequest(false, 5), """{ "isHousehold": false, "maxConcurrentStreams": 5, "allowsRemoteSignIn": false }""");
        JsonSnapshot.ShouldMatch(new CreateProfileRequest("Mia", IsKid: true), """{ "name": "Mia", "isKid": true, "isAccountAdmin": false }""");
        JsonSnapshot.ShouldMatch(new UpdateProfileRequest("Mia", false, true, "en-GB"), """{ "name": "Mia", "isKid": false, "isAccountAdmin": true, "language": "en-GB" }""");
        JsonSnapshot.ShouldMatch(new ChangePasswordRequest("old", "new"), """{ "currentPassword": "old", "newPassword": "new" }""");
        JsonSerializer.Deserialize<CreateAccountRequest>("""{ "email": "a@b.c", "password": "p", "profileName": "A" }""", StratosJson.Options)
            .Should().Be(new CreateAccountRequest("a@b.c", "p", "A"));
    }

    /// <summary>Verifies that the text form of the requests that carry a password, which is what a log would show, leaves it out.</summary>
    [Fact]
    public void ToString_AccountRequestsWithPasswords_LeaveThemOut()
    {
        // Act
        var text = new CreateAccountRequest("marko@example.com", "Tajna-Lozinka-1!", "Marko").ToString()
            + new ChangePasswordRequest("Stara-Lozinka-1!", "Nova-Lozinka-2!");

        // Assert
        text.Should().Contain("marko@example.com").And.NotContainAny("Tajna", "Stara", "Nova");
    }

    /// <summary>
    /// Verifies that a sign-in request without a password is rejected instead of read as <c>null</c>.
    /// </summary>
    [Fact]
    public void Deserialize_SignInRequestWithoutPassword_ThrowsJsonException()
    {
        // Arrange
        const string Json = """{ "email": "parent@example.com", "device": { "deviceId": "0199c1a0-0000-7000-8000-000000000004", "name": "a", "client": "b", "clientVersion": "c" } }""";

        // Act
        var act = () => JsonSerializer.Deserialize<SignInRequest>(Json, StratosJson.Options);

        // Assert
        act.Should().Throw<JsonException>();
    }

    /// <summary>
    /// Verifies that passwords and tokens never appear in the text form of a record, so logging one is safe.
    /// </summary>
    [Fact]
    public void ToString_RecordsWithSecrets_LeaveTheSecretsOut()
    {
        // Arrange
        const string Password = "not-a-real-password";
        const string AccessToken = "header.payload.signature";
        const string RefreshToken = "refresh-token-value";
        var signIn = new SignInRequest("parent@example.com", Password, new DeviceInfoDto(_deviceId, "TV", "SMP", "0.1.0"));
        var refresh = new RefreshRequest(RefreshToken);
        var tokens = new TokenResponse(AccessToken, _now, _accountId, UserRole.Viewer, _profileId, RefreshToken, _now);

        // Act
        var text = string.Concat(signIn.ToString(), refresh.ToString(), tokens.ToString(), new RefreshRequest().ToString());

        // Assert
        text.Should().NotContain(Password).And.NotContain(AccessToken).And.NotContain(RefreshToken);
        text.Should().Contain("parent@example.com").And.Contain(_profileId.ToString());
    }
}
