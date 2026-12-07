// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Video.Naming;
using Stratos.Plugin.Video.Scanning;

namespace Stratos.Plugin.Video.Tests.Scanning;

/// <summary>What the video scanner does with each kind of entry the library walk meets.</summary>
public sealed class VideoScannerTests
{
    /// <summary>Verifies the decision for a folder or a file, by its path.</summary>
    /// <param name="path">The path relative to the library root.</param>
    /// <param name="isDirectory">Whether the entry is a folder.</param>
    /// <param name="expected">The expected decision.</param>
    [Theory]
    // folders: descend, except extras, hidden and system folders
    [InlineData("Movie (2010)", true, ScanDecision.Descend)]
    [InlineData("Show/Season 1", true, ScanDecision.Descend)]
    [InlineData("Movie (2010)/Trailers", true, ScanDecision.Skip)]
    [InlineData("Movie (2010)/Featurettes", true, ScanDecision.Skip)]
    [InlineData("Movie (2010)/Extras", true, ScanDecision.Skip)]
    [InlineData("Movie (2010)/Sample", true, ScanDecision.Skip)]
    [InlineData(".hidden", true, ScanDecision.Skip)]
    [InlineData("Movie (2010)/@eaDir", true, ScanDecision.Skip)]
    [InlineData("#recycle", true, ScanDecision.Skip)]
    [InlineData("$RECYCLE.BIN", true, ScanDecision.Skip)]
    [InlineData("lost+found", true, ScanDecision.Skip)]
    // disc folders are resolved as the folder, never entered
    [InlineData("Movie (2010)/VIDEO_TS", true, ScanDecision.Resolve)]
    [InlineData("Movie (2010)/BDMV", true, ScanDecision.Resolve)]
    [InlineData("Movie (2010)/bdmv", true, ScanDecision.Resolve)]
    [InlineData("VIDEO_TS", true, ScanDecision.Skip)]
    // files: video resolves; extras, samples, hidden and other files are skipped
    [InlineData("Movie (2010)/Movie (2010).mkv", false, ScanDecision.Resolve)]
    [InlineData("Show/Season 1/Show S01E01.mp4", false, ScanDecision.Resolve)]
    [InlineData("Movie.ISO", false, ScanDecision.Resolve)]
    [InlineData("Movie (2010)/Movie (2010)-trailer.mkv", false, ScanDecision.Skip)]
    [InlineData("Movie (2010)/sample.mkv", false, ScanDecision.Skip)]
    [InlineData("Movie (2010)/Movie.sample.mkv", false, ScanDecision.Skip)]
    [InlineData("Movie (2010)/._Movie (2010).mkv", false, ScanDecision.Skip)]
    [InlineData("Movie (2010)/Movie (2010).srt", false, ScanDecision.Skip)]
    [InlineData("Movie (2010)/poster.jpg", false, ScanDecision.Skip)]
    [InlineData("Movie (2010)/Movie (2010).nfo", false, ScanDecision.Skip)]
    public async Task InspectAsync_Entry_DecidesByKindAndName(string path, bool isDirectory, ScanDecision expected)
    {
        // Arrange
        var scanner = new VideoScanner();

        // Act
        var decision = await scanner.InspectAsync(new ScanEntry(path, isDirectory, isDirectory ? null : 1024), TestContext.Current.CancellationToken);

        // Assert
        decision.Should().Be(expected);
    }

    /// <summary>An over-long path is explicitly left out by the scanner before name parsing.</summary>
    [Fact]
    public async Task InspectAsync_OverlongPath_SkipsEntry()
    {
        var scanner = new VideoScanner();
        var path = new string('a', NamingRegex.MaxInputLength + 1) + ".mkv";

        var decision = await scanner.InspectAsync(new ScanEntry(path, false, 1024), TestContext.Current.CancellationToken);

        decision.Should().Be(ScanDecision.Skip);
    }
}
