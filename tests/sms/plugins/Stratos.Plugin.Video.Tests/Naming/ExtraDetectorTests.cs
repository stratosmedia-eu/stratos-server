// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: test cases carried over to xUnit v3 and AwesomeAssertions, paths are relative to the library root (no library root argument), audio extras (theme songs) are not the Video plugin's business and are left out, the result is a Video plugin enum, 2026-10-11.
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/Video/ExtraTests.cs @ 83d0d0e

using Stratos.Plugin.Video.Naming;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>Extras folders, extras files, and samples are recognised so the scanner can leave them out.</summary>
public sealed class ExtraDetectorTests
{
    /// <summary>The kind of an extra by its file name; <c>null</c> for a regular file.</summary>
    /// <param name="path">The relative file path.</param>
    /// <param name="expected">The expected kind, or <c>null</c>.</param>
    [Theory]
    [InlineData("trailer.mp4", VideoExtraKind.Trailer)]
    [InlineData("trailer2.mp4", VideoExtraKind.Trailer)]
    [InlineData("300-trailer.mp4", VideoExtraKind.Trailer)]
    [InlineData("300.trailer.mp4", VideoExtraKind.Trailer)]
    [InlineData("300_trailer.mp4", VideoExtraKind.Trailer)]
    [InlineData("300 - trailer.mp4", VideoExtraKind.Trailer)]
    [InlineData("trailer.mp3", null)]
    [InlineData("stuff trailerthings.mkv", null)]
    [InlineData("theme.mp3", null)]
    [InlineData("theme.mkv", null)]
    [InlineData("300-scene.mp4", VideoExtraKind.Scene)]
    [InlineData("300-scene2.mp4", VideoExtraKind.Scene)]
    [InlineData("300-clip.mp4", VideoExtraKind.Clip)]
    [InlineData("300-deleted.mp4", VideoExtraKind.DeletedScene)]
    [InlineData("300-deletedscene.mp4", VideoExtraKind.DeletedScene)]
    [InlineData("300-interview.mp4", VideoExtraKind.Interview)]
    [InlineData("300-behindthescenes.mp4", VideoExtraKind.BehindTheScenes)]
    [InlineData("300-featurette.mp4", VideoExtraKind.Featurette)]
    [InlineData("300-short.mp4", VideoExtraKind.ShortFilm)]
    [InlineData("300-extra.mp4", VideoExtraKind.Other)]
    [InlineData("300-other.mp4", VideoExtraKind.Other)]
    [InlineData("sample.mp4", VideoExtraKind.Sample)]
    [InlineData("sample1.mp4", VideoExtraKind.Sample)]
    [InlineData("Sample2.mkv", VideoExtraKind.Sample)]
    [InlineData("300-sample.mp4", VideoExtraKind.Sample)]
    [InlineData("300.sample.mp4", VideoExtraKind.Sample)]
    [InlineData("300_sample.mp4", VideoExtraKind.Sample)]
    [InlineData("300 - sample.mp4", VideoExtraKind.Sample)]
    [InlineData("I Live In A Trailer.mp4", null)]
    [InlineData("The DNA Sample.mp4", null)]
    public void Detect_FileName_ReturnsKind(string path, VideoExtraKind? expected)
    {
        ExtraDetector.Detect(path, isDirectory: false).Should().Be(expected);
    }

    /// <summary>A video file in an extras folder is an extra of that kind.</summary>
    /// <param name="kind">The expected kind.</param>
    /// <param name="directory">The folder name.</param>
    [Theory]
    [InlineData(VideoExtraKind.BehindTheScenes, "behind the scenes")]
    [InlineData(VideoExtraKind.DeletedScene, "deleted scenes")]
    [InlineData(VideoExtraKind.Interview, "interviews")]
    [InlineData(VideoExtraKind.Scene, "scenes")]
    [InlineData(VideoExtraKind.Sample, "samples")]
    [InlineData(VideoExtraKind.ShortFilm, "shorts")]
    [InlineData(VideoExtraKind.Trailer, "trailers")]
    [InlineData(VideoExtraKind.Featurette, "featurettes")]
    [InlineData(VideoExtraKind.Clip, "clips")]
    [InlineData(VideoExtraKind.ThemeVideo, "backdrops")]
    [InlineData(VideoExtraKind.Other, "extra")]
    [InlineData(VideoExtraKind.Other, "extras")]
    [InlineData(VideoExtraKind.Other, "other")]
    [InlineData(VideoExtraKind.Other, "BONUS")]
    [InlineData(VideoExtraKind.Other, "Bonus Features")]
    [InlineData(VideoExtraKind.Other, "Special Features")]
    public void Detect_FileInExtrasFolder_ReturnsKind(VideoExtraKind kind, string directory)
    {
        ExtraDetector.Detect(directory + "/300.mp4", isDirectory: false).Should().Be(kind);
        ExtraDetector.Detect("300/" + directory + "/something.mkv", isDirectory: false).Should().Be(kind);
    }

    /// <summary>The extras folder itself is an extra, so the scanner can skip it whole.</summary>
    /// <param name="kind">The expected kind.</param>
    /// <param name="directory">The folder name.</param>
    [Theory]
    [InlineData(VideoExtraKind.BehindTheScenes, "behind the scenes")]
    [InlineData(VideoExtraKind.DeletedScene, "deleted scenes")]
    [InlineData(VideoExtraKind.Interview, "interviews")]
    [InlineData(VideoExtraKind.Scene, "scenes")]
    [InlineData(VideoExtraKind.Sample, "samples")]
    [InlineData(VideoExtraKind.ShortFilm, "shorts")]
    [InlineData(VideoExtraKind.Trailer, "trailers")]
    [InlineData(VideoExtraKind.Featurette, "featurettes")]
    [InlineData(VideoExtraKind.Clip, "clips")]
    [InlineData(VideoExtraKind.ThemeVideo, "backdrops")]
    [InlineData(VideoExtraKind.Other, "extra")]
    [InlineData(VideoExtraKind.Other, "extras")]
    [InlineData(VideoExtraKind.Other, "other")]
    public void Detect_ExtrasFolder_ReturnsKind(VideoExtraKind kind, string directory)
    {
        ExtraDetector.Detect("300/" + directory, isDirectory: true).Should().Be(kind);
    }

    /// <summary>A folder whose name only looks like an extras folder is not one.</summary>
    /// <param name="directory">The folder name.</param>
    [Theory]
    [InlineData("gibberish")]
    [InlineData("not a scene")]
    [InlineData("The Big Short")]
    public void Detect_OrdinaryFolder_ReturnsNull(string directory)
    {
        ExtraDetector.Detect(directory + "/300.mp4", isDirectory: false).Should().BeNull();
        ExtraDetector.Detect("300/" + directory + "/something.mkv", isDirectory: false).Should().BeNull();
        ExtraDetector.Detect("data/something/Movies/300/" + directory + "/whoknows.mp4", isDirectory: false).Should().BeNull();
        ExtraDetector.Detect("data/something/Movies/" + directory + "/" + directory + ".mp4", isDirectory: false).Should().BeNull();
    }

    /// <summary>A library whose top-level folder is called like an extras folder is not made of extras: the root is not in the relative path.</summary>
    [Fact]
    public void Detect_FileAtLibraryRoot_ReturnsNull()
    {
        ExtraDetector.Detect("300.mp4", isDirectory: false).Should().BeNull();
    }

    /// <summary>In a TV library the extras folder holds the specials, so it is not an extra.</summary>
    [Fact]
    public void Detect_ExtrasFolderInTvLibrary_IsNotAnExtra()
    {
        ExtraDetector.Detect("Show/Extras/Making of.mkv", isDirectory: false, extrasFolderIsSpecials: true).Should().BeNull();
        ExtraDetector.Detect("Show/Featurettes/Making of.mkv", isDirectory: false, extrasFolderIsSpecials: true).Should().Be(VideoExtraKind.Featurette);
    }
}
