// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.MediaEngine.Commands;

namespace Stratos.MediaEngine.Tests.Commands;

/// <summary>Tests filter graphs and FFmpeg's two levels of escaping. <c>FfmpegRunnerTests</c> checks the same with the real FFmpeg.</summary>
public sealed class FilterGraphTests
{
    /// <summary>Verifies the first level: a value is single-quoted, and a quote inside it is closed, escaped, and reopened.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="expected">The quoted value.</param>
    [Theory]
    [InlineData("plain", "'plain'")]
    [InlineData("a:b,c;d[e]f\\g", "'a:b,c;d[e]f\\g'")]
    [InlineData("it's", @"'it'\''s'")]
    [InlineData(" spaced ", "' spaced '")]
    [InlineData("", "''")]
    public void QuoteValue_Text_QuotesForFilterOptions(string value, string expected)
    {
        // Act
        var quoted = FilterEscaping.QuoteValue(value);

        // Assert
        quoted.Should().Be(expected);
    }

    /// <summary>Verifies the second level: each graph special character gets a backslash.</summary>
    [Fact]
    public void EscapeForGraph_SpecialCharacters_AddsBackslashes()
    {
        // Act
        var escaped = FilterEscaping.EscapeForGraph(@"a\b'c[d]e,f;g:h=i");

        // Assert
        escaped.Should().Be(@"a\\b\'c\[d\]e\,f\;g:h=i");
    }

    /// <summary>Verifies a whole filter with a value that has every special character of both levels.</summary>
    [Fact]
    public void ToString_ValueWithSpecials_EscapesBothLevels()
    {
        // Arrange
        var filter = new Filter("subtitles").With("filename", "/media/it's [x]: a, b; c.srt");

        // Act
        var text = filter.ToString();

        // Assert
        text.Should().Be(@"subtitles=filename=\'/media/it\'\\\'\'s \[x\]: a\, b\; c.srt\'");
    }

    /// <summary>Verifies chains, labels, numbers in the invariant culture, and the separators of a graph.</summary>
    [Fact]
    public void ToString_ChainsWithLabels_WritesGraph()
    {
        // Arrange
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("hr-HR");
        try
        {
            var graph = new FilterGraph(
                new FilterChain(new Filter("scale").With("w", 1280).With("h", -2), new Filter("setsar").With("r", 1.5)).From("0:v").To("main"),
                new FilterChain(new Filter("null")).From("main").To("out"));

            // Act
            var text = graph.ToString();

            // Assert
            text.Should().Be(@"[0:v]scale=w=\'1280\':h=\'-2\',setsar=r=\'1.5\'[main];[main]null[out]");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Verifies that names and labels with characters that would change the graph are refused.</summary>
    [Fact]
    public void Names_SpecialCharacters_Throw()
    {
        // Act
        Action[] acts =
        [
            () => _ = new Filter("scale,drawtext"),
            () => _ = new Filter("scale").With("w;x", "1"),
            () => _ = new FilterChain(new Filter("null")).From("a]b"),
            () => _ = new Filter("null").With("v", "a\0b"),
            () => _ = new Filter("null").With("v", double.NaN),
            () => _ = new FilterGraph(),
        ];

        // Assert
        foreach (var act in acts)
        {
            act.Should().Throw<ArgumentException>();
        }
    }
}
