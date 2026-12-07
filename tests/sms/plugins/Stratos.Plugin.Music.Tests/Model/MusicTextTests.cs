// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Music.Model;

namespace Stratos.Plugin.Music.Tests.Model;

/// <summary>Tests for <see cref="MusicText"/>: the text rules of the music model.</summary>
public sealed class MusicTextTests
{
    /// <summary>Verifies how a tag value is cleaned.</summary>
    /// <param name="raw">The value as tagged.</param>
    /// <param name="expected">The clean value, or <c>null</c> for nothing.</param>
    [Theory]
    [InlineData("  Abbey   Road ", "Abbey Road")]
    [InlineData("Line\none", "Line one")]
    [InlineData("Bell\u0007", "Bell")]
    [InlineData("Café", "Café")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Clean_Value_IsCleaned(string? raw, string? expected)
    {
        // Act
        var clean = MusicText.Clean(raw);

        // Assert
        clean.Should().Be(expected);
    }

    /// <summary>Verifies that a long value is cut to the limit without splitting a surrogate pair.</summary>
    [Fact]
    public void Clean_TooLong_IsCutWithoutBreakingAPair()
    {
        // Arrange
        var raw = new string('a', MusicText.MaxLength - 1) + "😀😀";

        // Act
        var clean = MusicText.Clean(raw);

        // Assert
        clean.Should().HaveLength(MusicText.MaxLength - 1);
    }

    /// <summary>Verifies that names differing only in case and spacing fold to one form.</summary>
    [Fact]
    public void Fold_CaseAndSpacing_AreIgnored()
    {
        // Arrange
        string[] names = ["AC/DC", " ac/dc", "Ac/Dc  "];

        // Act
        var folded = names.Select(MusicText.Fold).Distinct();

        // Assert
        folded.Should().Equal("ac/dc");
    }

    /// <summary>Verifies which texts are release dates.</summary>
    /// <param name="value">The text.</param>
    /// <param name="expected">Whether it is a release date.</param>
    [Theory]
    [InlineData("1973", true)]
    [InlineData("1973-03", true)]
    [InlineData("1973-03-01", true)]
    [InlineData("2024-02-29", true)]
    [InlineData("2023-02-29", false)]
    [InlineData("1973-13", false)]
    [InlineData("0000", false)]
    [InlineData("73", false)]
    [InlineData("1973/03/01", false)]
    [InlineData("1973-03-01T00:00", false)]
    public void IsReleaseDate_Text_IsChecked(string value, bool expected)
    {
        // Act
        var valid = MusicText.IsReleaseDate(value);

        // Assert
        valid.Should().Be(expected);
    }

    /// <summary>Verifies which texts are ISRCs in compact form.</summary>
    /// <param name="value">The text.</param>
    /// <param name="expected">Whether it is an ISRC.</param>
    [Theory]
    [InlineData("GBAYE6300412", true)]
    [InlineData("USRC17607839", true)]
    [InlineData("GB-AYE-63-00412", false)]
    [InlineData("gbaye6300412", false)]
    public void IsIsrc_Text_IsChecked(string value, bool expected)
    {
        // Act
        var valid = MusicText.IsIsrc(value);

        // Assert
        valid.Should().Be(expected);
    }
}
