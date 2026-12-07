// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Server;

namespace Stratos.Sdk.Tests.Server;

/// <summary>
/// Snapshot tests for the server information contracts.
/// </summary>
public sealed class ServerDtoTests
{
    /// <summary>
    /// Verifies the wire form of the public server information.
    /// </summary>
    [Fact]
    public void Serialize_ServerInfo_MatchesSnapshot()
    {
        // Arrange
        var info = new ServerInfoDto(
            Guid.Parse("0199c1a0-0000-7000-8000-0000000000aa"),
            "Home NAS",
            "0.1.0",
            "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8");

        // Assert
        JsonSnapshot.ShouldMatch(info, """
            {
              "id": "0199c1a0-0000-7000-8000-0000000000aa",
              "name": "Home NAS",
              "version": "0.1.0",
              "publicKey": "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8"
            }
            """);
    }

    /// <summary>
    /// Verifies the wire form of the server's addresses: the local ones before the external ones, both lists
    /// left out when empty (the snapshot above).
    /// </summary>
    [Fact]
    public void Serialize_ServerInfoWithAddresses_MatchesSnapshot()
    {
        // Arrange
        var info = new ServerInfoDto(
            Guid.Parse("0199c1a0-0000-7000-8000-0000000000aa"),
            "Home NAS",
            "0.1.0",
            "AAEC",
            LocalUrls: ["http://192.168.1.20:8790"],
            ExternalUrls: ["https://media.example.org"]);

        // Assert
        JsonSnapshot.ShouldMatch(info, """
            {
              "id": "0199c1a0-0000-7000-8000-0000000000aa",
              "name": "Home NAS",
              "version": "0.1.0",
              "publicKey": "AAEC",
              "localUrls": ["http://192.168.1.20:8790"],
              "externalUrls": ["https://media.example.org"]
            }
            """);
    }

    /// <summary>
    /// Verifies the wire form of the setup status, and of the flag in the server information that says a server
    /// waits for its setup (the test above shows that a server that is set up leaves the flag out).
    /// </summary>
    [Fact]
    public void Serialize_SetupStatus_MatchesSnapshot()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 10, 12, 14, 30, 0, TimeSpan.Zero);
        var status = new SetupStatusDto(CodeRequired: true, now, now.AddMinutes(30));
        var unclaimed = new ServerInfoDto(Guid.Parse("0199c1a0-0000-7000-8000-0000000000aa"), "Home NAS", "0.1.0", "AAEC", SetupRequired: true);

        // Assert
        JsonSnapshot.ShouldMatch(status, """{ "codeRequired": true, "serverTime": "2026-10-12T14:30:00Z", "codeExpiresAt": "2026-10-12T15:00:00Z" }""");
        JsonSnapshot.ShouldMatch(unclaimed, """
            { "id": "0199c1a0-0000-7000-8000-0000000000aa", "name": "Home NAS", "version": "0.1.0", "publicKey": "AAEC", "setupRequired": true }
            """);
    }

    /// <summary>
    /// Verifies the wire form of the first-run setup request and its answer, with the enums in camel case and
    /// the optional setup code left out when there is none.
    /// </summary>
    [Fact]
    public void Serialize_SetupAdmin_MatchesSnapshot()
    {
        // Arrange
        var request = new SetupAdminRequest("ana@example.test", "a-password", "Ana", "Europe/Zagreb", TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "hr", "en-GB");
        var response = new SetupAdminResponse(Guid.Parse("0199c1a0-0000-7000-8000-0000000000aa"), Guid.Parse("0199c1a0-0000-7000-8000-0000000000bb"));

        // Assert
        JsonSnapshot.ShouldMatch(request, """
            {
              "email": "ana@example.test",
              "password": "a-password",
              "profileName": "Ana",
              "timeZone": "Europe/Zagreb",
              "timeFormat": "twentyFourHour",
              "dateFormat": "dayMonthYear",
              "serverLanguage": "hr",
              "adminLanguage": "en-GB"
            }
            """);
        JsonSnapshot.ShouldMatch(response, """
            {
              "accountId": "0199c1a0-0000-7000-8000-0000000000aa",
              "profileId": "0199c1a0-0000-7000-8000-0000000000bb"
            }
            """);
    }

    /// <summary>
    /// Verifies that the text form of the setup request, which is what a log would show, holds neither the
    /// password nor the setup code.
    /// </summary>
    [Fact]
    public void ToString_SetupAdminRequest_LeavesTheSecretsOut()
    {
        // Arrange
        var request = new SetupAdminRequest("ana@example.test", "Secret-Passw0rd-7Qx", "Ana", "UTC", TimeFormat.TwelveHour, DateFormat.YearMonthDay, "en", "en", "ABCD-EFGH-JKLM");

        // Act
        var text = request.ToString();

        // Assert
        text.Should().Contain("ana@example.test").And.NotContain("Secret-Passw0rd-7Qx").And.NotContain("ABCD");
    }
}
