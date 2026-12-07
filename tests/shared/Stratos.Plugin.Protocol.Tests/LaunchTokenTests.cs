// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Protocol.Tests;

/// <summary>Tests the launch token: its form, and that only the exact token is accepted.</summary>
public sealed class LaunchTokenTests
{
    /// <summary>Verifies that new tokens are well formed and never repeat.</summary>
    [Fact]
    public void Create_ManyTokens_AreWellFormedAndDistinct()
    {
        // Act
        var tokens = Enumerable.Range(0, 100).Select(_ => LaunchToken.Create()).ToArray();

        // Assert
        tokens.Should().OnlyContain(token => LaunchToken.IsWellFormed(token));
        tokens.Should().OnlyHaveUniqueItems();
    }

    /// <summary>Verifies that the exact token with the bearer prefix matches, and every near miss does not.</summary>
    [Fact]
    public void Matches_ExactAndAlteredTokens_MatchesExactTokenOnly()
    {
        // Arrange
        var token = LaunchToken.Create();
        var other = LaunchToken.Create();

        // Act + Assert
        LaunchToken.Matches(LaunchToken.ToAuthorization(token), token).Should().BeTrue();
        LaunchToken.Matches(null, token).Should().BeFalse();
        LaunchToken.Matches(token, token).Should().BeFalse("the bearer prefix is required");
        LaunchToken.Matches("bearer " + token, token).Should().BeFalse();
        LaunchToken.Matches(LaunchToken.ToAuthorization(other), token).Should().BeFalse();
        LaunchToken.Matches(LaunchToken.ToAuthorization(token + "A"), token).Should().BeFalse();
        LaunchToken.Matches(LaunchToken.ToAuthorization(token[..^1]), token).Should().BeFalse();
    }

    /// <summary>Verifies that a host that passes a malformed expected token is told at once.</summary>
    [Fact]
    public void Matches_MalformedExpected_Throws()
    {
        // Act
        var act = () => LaunchToken.Matches("Bearer x", "short");

        // Assert
        act.Should().Throw<ArgumentException>();
    }
}
