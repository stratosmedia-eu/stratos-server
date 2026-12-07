// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Store;

namespace Stratos.Core.Tests.Store;

/// <summary>Tests the order of Semantic Versioning 2.0.0, with the examples of the specification (§11).</summary>
public sealed class SemanticVersionTests
{
    /// <summary>Verifies that each version ranks below the next one.</summary>
    /// <param name="lower">The lower version.</param>
    /// <param name="higher">The higher version.</param>
    [Theory]
    [InlineData("1.0.0", "2.0.0")]
    [InlineData("2.0.0", "2.1.0")]
    [InlineData("2.1.0", "2.1.1")]
    [InlineData("1.9.0", "1.10.0")]
    [InlineData("1.0.0-alpha", "1.0.0-alpha.1")]
    [InlineData("1.0.0-alpha.1", "1.0.0-alpha.beta")]
    [InlineData("1.0.0-alpha.beta", "1.0.0-beta")]
    [InlineData("1.0.0-beta", "1.0.0-beta.2")]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.11")]
    [InlineData("1.0.0-beta.11", "1.0.0-rc.1")]
    [InlineData("1.0.0-rc.1", "1.0.0")]
    public void Compare_OrderedPair_RanksLowerFirst(string lower, string higher)
    {
        // Act + Assert
        SemanticVersion.Compare(lower, higher).Should().BeNegative();
        SemanticVersion.Compare(higher, lower).Should().BePositive();
    }

    /// <summary>Verifies that build metadata does not change the rank.</summary>
    [Fact]
    public void Compare_BuildMetadata_IsIgnored()
    {
        // Act + Assert
        SemanticVersion.Compare("1.0.0+build.1", "1.0.0+build.2").Should().Be(0);
        SemanticVersion.Compare("1.0.0", "1.0.0").Should().Be(0);
    }
}
