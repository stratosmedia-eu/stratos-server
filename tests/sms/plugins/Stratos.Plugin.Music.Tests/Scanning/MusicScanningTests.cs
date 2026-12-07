// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Music.Scanning;
using Stratos.Sdk;

namespace Stratos.Plugin.Music.Tests.Scanning;

/// <summary>Tests for the music scanner, resolver, and file-name reading (MUS-02).</summary>
public sealed class MusicScanningTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies what the scanner enters, resolves, and skips.</summary>
    /// <param name="path">The entry.</param>
    /// <param name="isDirectory">Whether it is a folder.</param>
    /// <param name="expected">The decision.</param>
    [Theory]
    [InlineData("ABBA", true, ScanDecision.Descend)]
    [InlineData("ABBA/01.flac", false, ScanDecision.Resolve)]
    [InlineData("ABBA/01.OPUS", false, ScanDecision.Resolve)]
    [InlineData("ABBA/cover.jpg", false, ScanDecision.Skip)]
    [InlineData("Book/part1.m4b", false, ScanDecision.Skip)]
    [InlineData("ABBA/._01.flac", false, ScanDecision.Skip)]
    [InlineData("@eaDir", true, ScanDecision.Skip)]
    public async Task InspectAsync_Entry_IsDecided(string path, bool isDirectory, ScanDecision expected)
    {
        // Act
        var decision = await new MusicScanner().InspectAsync(new ScanEntry(path, isDirectory), Cancel);

        // Assert
        decision.Should().Be(expected);
    }

    /// <summary>Verifies how a file name is read.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="title">The expected title.</param>
    /// <param name="track">The expected track (0 for none).</param>
    /// <param name="disc">The expected disc (0 for none).</param>
    [Theory]
    [InlineData("01 - Dancing Queen.flac", "Dancing Queen", 1, 0)]
    [InlineData("02. Money.mp3", "Money", 2, 0)]
    [InlineData("1-03 Hey You.flac", "Hey You", 3, 1)]
    [InlineData("07 Song_Name.ogg", "Song_Name", 7, 0)]
    [InlineData("1984.mp3", "1984", 0, 0)]
    [InlineData("Intro.mp3", "Intro", 0, 0)]
    public void Parse_FileName_IsRead(string name, string title, int track, int disc)
    {
        // Act
        var parsed = TrackFileName.Parse(name);

        // Assert
        parsed.Should().Be(new TrackFileName(title, track == 0 ? null : track, disc == 0 ? null : disc));
    }

    /// <summary>Verifies that the resolver makes a parentless track from the name, and nothing from a folder.</summary>
    [Fact]
    public async Task ResolveAsync_AudioFileAndFolder_TrackOrNothing()
    {
        // Act
        var track = await new MusicItemResolver().ResolveAsync(new ScanEntry("ABBA/Arrival/02 Dancing Queen.flac", false, 10), Cancel);
        var folder = await new MusicItemResolver().ResolveAsync(new ScanEntry("ABBA", true), Cancel);

        // Assert
        track!.Item.Kind.Should().Be(ItemKind.Track);
        (track.Item.Title, track.Item.IndexNumber, track.Item.Parent).Should().Be(("Dancing Queen", 2, null));
        folder.Should().BeNull();
    }
}
