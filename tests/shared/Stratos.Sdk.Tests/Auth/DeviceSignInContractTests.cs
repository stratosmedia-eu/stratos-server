// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Auth;

namespace Stratos.Sdk.Tests.Auth;

/// <summary>Tests the device sign-in contracts (AUTH-07): the user code, the QR link, the wire forms, and secrets kept out of <c>ToString</c>.</summary>
public sealed class DeviceSignInContractTests
{
    private static readonly Guid _serverId = Guid.Parse("0199c1a0-0000-7000-8000-0000000000aa");

    /// <summary>Verifies that a user code is read whatever its case, spaces and dashes.</summary>
    /// <param name="typed">The code as a person typed it.</param>
    [Theory]
    [InlineData("BCDF-GHJK")]
    [InlineData("bcdfghjk")]
    [InlineData(" bcdf ghjk ")]
    [InlineData("B-C-D-F-G-H-J-K")]
    public void Normalize_TypedVariants_GiveTheSameCode(string typed)
    {
        // Act
        var code = DeviceUserCode.Normalize(typed);

        // Assert
        code.Should().Be("BCDFGHJK");
    }

    /// <summary>Verifies that anything that is not eight letters of the alphabet is no user code.</summary>
    /// <param name="typed">A text that is not a user code.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("BCDF-GHJ")]
    [InlineData("BCDF-GHJKL")]
    [InlineData("ABCD-EFGH")]
    [InlineData("BCDF-GHJ1")]
    [InlineData("BCDF\u0000GHJK")]
    [InlineData("BCDFGHJKBCDFGHJKBCDFGHJKBCDFGHJKBCDF")]
    public void Normalize_NotAUserCode_ReturnsNull(string? typed)
    {
        // Act
        var code = DeviceUserCode.Normalize(typed);

        // Assert
        code.Should().BeNull();
    }

    /// <summary>Verifies the display form <c>XXXX-XXXX</c>.</summary>
    [Fact]
    public void Format_NormalizedCode_PutsADashInTheMiddle()
    {
        // Act
        var shown = DeviceUserCode.Format("BCDFGHJK");

        // Assert
        shown.Should().Be("BCDF-GHJK");
    }

    /// <summary>Verifies that the QR link carries the server and the user code only, the code in the fragment, and reads back.</summary>
    [Fact]
    public void Link_CreateThenParse_RoundTrips()
    {
        // Act
        var link = DeviceSignInLink.Create(_serverId, "bcdf-ghjk");
        var parsed = DeviceSignInLink.TryParse(link, out var serverId, out var userCode);

        // Assert
        link.Should().Be("stratos://device-sign-in?server=0199c1a0-0000-7000-8000-0000000000aa#BCDF-GHJK");
        parsed.Should().BeTrue();
        serverId.Should().Be(_serverId);
        userCode.Should().Be("BCDFGHJK");
    }

    /// <summary>Verifies that hostile or foreign links are refused and set nothing.</summary>
    /// <param name="link">A text that is not a device sign-in link.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://example.com/device-sign-in?server=0199c1a0-0000-7000-8000-0000000000aa#BCDF-GHJK")]
    [InlineData("stratos://device-sign-in?server=0199c1a0-0000-7000-8000-0000000000aa")]
    [InlineData("stratos://device-sign-in?server=00000000-0000-0000-0000-000000000000#BCDF-GHJK")]
    [InlineData("stratos://device-sign-in?server=not-a-guid#BCDF-GHJK")]
    [InlineData("stratos://device-sign-in?server=0199c1a0-0000-7000-8000-0000000000aa#AAAA-AAAA")]
    [InlineData("stratos://device-sign-in?server=0199c1a0-0000-7000-8000-0000000000aa&x=1#BCDF-GHJK")]
    public void Link_Hostile_IsRefused(string? link)
    {
        // Act
        var parsed = DeviceSignInLink.TryParse(link, out var serverId, out var userCode);

        // Assert
        parsed.Should().BeFalse();
        serverId.Should().BeEmpty();
        userCode.Should().BeNull();
    }

    /// <summary>Verifies the wire form of the start answer: camelCase, the interval as milliseconds.</summary>
    [Fact]
    public void Serialize_StartResponse_MatchesSnapshot()
    {
        // Arrange
        var response = new DeviceSignInStartResponse("not-a-real-device-code", "BCDF-GHJK", new DateTimeOffset(2026, 10, 24, 12, 5, 0, TimeSpan.Zero), 5000);

        // Assert
        JsonSnapshot.ShouldMatch(response, """
            {
              "deviceCode": "not-a-real-device-code",
              "userCode": "BCDF-GHJK",
              "expiresAt": "2026-10-24T12:05:00Z",
              "intervalMs": 5000
            }
            """);
    }

    /// <summary>Verifies that the device code and the authenticator code never appear in <c>ToString</c>.</summary>
    [Fact]
    public void ToString_SecretBearingRecords_LeaveTheSecretsOut()
    {
        // Arrange
        var start = new DeviceSignInStartResponse("secret-device-code", "BCDF-GHJK", DateTimeOffset.UnixEpoch, 5000);
        var poll = new DeviceSignInTokenRequest("secret-device-code");
        var approval = new DeviceSignInApprovalRequest("BCDF-GHJK", true, "123456");

        // Act
        var texts = new[] { start.ToString(), poll.ToString(), approval.ToString() };

        // Assert
        texts.Should().AllSatisfy(text => text.Should().NotContain("secret-device-code").And.NotContain("123456"));
        start.ToString().Should().Contain("BCDF-GHJK");
    }
}
