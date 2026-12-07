// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using System.Text;
using Stratos.Plugin.Video.Metadata.Local;

namespace Stratos.Plugin.Video.Tests.Metadata.Local;

/// <summary>
/// An <c>.nfo</c> is untrusted: none of these may throw, and each must return within a second.
/// </summary>
public sealed class NfoReaderHostileInputTests
{
    /// <summary>Gets the hostile documents by name.</summary>
    public static TheoryData<string> Cases { get; } = new()
    {
        "entity-expansion",
        "external-entity",
        "oversize",
        "deep-nesting",
        "control-characters",
        "wrong-root",
        "truncated",
        "binary",
    };

    /// <summary>
    /// Verifies that a hostile document gives no metadata, no exception, and returns within one second.
    /// </summary>
    /// <param name="name">The name of the case.</param>
    [Theory]
    [MemberData(nameof(Cases))]
    public void Read_HostileDocument_ReturnsNullQuickly(string name)
    {
        // Arrange
        var content = Build(name);

        // Act
        var clock = Stopwatch.StartNew();
        var result = Record.Exception(() => NfoReader.Read(content, "movie"));
        var metadata = NfoReader.Read(content, "movie");
        clock.Stop();

        // Assert
        result.Should().BeNull();
        metadata.Should().BeNull();
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    /// <summary>
    /// Verifies that a hostile season document gives no metadata, no exception, and returns within one second.
    /// </summary>
    /// <param name="name">The name of the case.</param>
    [Theory]
    [MemberData(nameof(Cases))]
    public void Read_HostileSeasonDocument_ReturnsNullQuickly(string name)
    {
        // Arrange
        var content = Build(name, "season");

        // Act
        var clock = Stopwatch.StartNew();
        var result = Record.Exception(() => NfoReader.Read(content, "season"));
        var metadata = NfoReader.Read(content, "season");
        clock.Stop();

        // Assert
        result.Should().BeNull();
        metadata.Should().BeNull();
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    /// <summary>
    /// Verifies that a document that is exactly at the size limit is still read.
    /// </summary>
    [Fact]
    public void Read_DocumentAtSizeLimit_IsRead()
    {
        // Arrange
        var head = "<movie><title>Big</title><plot>";
        var tail = "</plot></movie>";
        var padding = new string('a', NfoReader.MaxBytes - head.Length - tail.Length);
        var content = Encoding.UTF8.GetBytes(head + padding + tail);

        // Act
        var metadata = NfoReader.Read(content, "movie");

        // Assert
        content.Length.Should().Be(NfoReader.MaxBytes);
        metadata.Should().NotBeNull();
        metadata.Title.Should().Be("Big");
    }

    /// <summary>
    /// Verifies that a season document that is exactly at the size limit is still read.
    /// </summary>
    [Fact]
    public void Read_SeasonDocumentAtSizeLimit_IsRead()
    {
        // Arrange
        var head = "<season><title>Big Season</title><plot>";
        var tail = "</plot></season>";
        var padding = new string('a', NfoReader.MaxBytes - head.Length - tail.Length);
        var content = Encoding.UTF8.GetBytes(head + padding + tail);

        // Act
        var metadata = NfoReader.Read(content, "season");

        // Assert
        content.Length.Should().Be(NfoReader.MaxBytes);
        metadata.Should().NotBeNull();
        metadata.Title.Should().Be("Big Season");
    }

    private static byte[] Build(string name, string root = "movie")
    {
        var text = name switch
        {
            "entity-expansion" => $"<?xml version=\"1.0\"?><!DOCTYPE lolz [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\">"
                + "<!ENTITY c \"&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;\"><!ENTITY d \"&c;&c;&c;&c;&c;&c;&c;&c;&c;&c;\">]><" + root + "><title>&d;</title></" + root + ">",
            "external-entity" => $"<?xml version=\"1.0\"?><!DOCTYPE {root} [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><{root}><title>&x;</title></{root}>",
            "oversize" => $"<{root}><title>Huge</title><plot>" + new string('a', NfoReader.MaxBytes) + $"</plot></{root}>",
            "deep-nesting" => $"<{root}><title>Deep</title>" + string.Concat(Enumerable.Repeat("<a>", 5000)) + string.Concat(Enumerable.Repeat("</a>", 5000)) + $"</{root}>",
            "control-characters" => $"<{root}><title>Bad\u0001\u0002Title</title></{root}>",
            "wrong-root" => "<html><body><title>Not a valid document</title></body></html>",
            "truncated" => $"<{root}><title>Cut off",
            _ => string.Empty,
        };

        return name == "binary"
            ? Enumerable.Range(0, 4096).Select(i => (byte)(i * 31 % 256)).ToArray()
            : Encoding.UTF8.GetBytes(text);
    }
}
