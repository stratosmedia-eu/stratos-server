// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Running;

namespace Stratos.MediaEngine.Tests.Running;

/// <summary>Tests the log-safe form of an FFmpeg argument list (D12): paths and URLs gone, options and their order kept.</summary>
public sealed class ArgumentRedactorTests
{
    /// <summary>Verifies that an input path and an output path are replaced, the output keeps its extension, and the options stay in order.</summary>
    [Fact]
    public void Redact_FileInputAndWebpOutput_ReplacesPathsKeepsOptions()
    {
        // Arrange
        var arguments = new[] { "-y", "-i", "/media/Movies/Dr. No (1962)/Dr. No.mkv", "-map", "0:s:0", "-c:s", "webvtt", "-f", "webvtt", "/cache/subtitles/abc.webp" };

        // Act
        var line = ArgumentRedactor.Redact(arguments);

        // Assert
        line.Should().Be("-y -i <input> -map 0:s:0 -c:s webvtt -f webvtt <output>.webp");
    }

    /// <summary>Verifies that a loopback share URL keeps its scheme and host shape, and that other URLs are replaced whole.</summary>
    [Fact]
    public void Redact_LoopbackShareAndOtherUrls_KeepTheLoopbackShape()
    {
        // Arrange
        var loopback = new[] { "-protocol_whitelist", "http,tcp", "-i", "http://127.0.0.1:43127/share/Movies/Dr.%20No.mkv", "out.m4s" };
        var remote = new[] { "-i", "https://example.test/private/film.mkv", "out.ts" };

        // Act
        var local = ArgumentRedactor.Redact(loopback);
        var external = ArgumentRedactor.Redact(remote);

        // Assert
        local.Should().Be("-protocol_whitelist http,tcp -i http://127.0.0.1:<port>/<path> <output>.m4s");
        external.Should().Be("-i <url> <output>.ts");
    }

    /// <summary>Verifies that option values are kept exactly, including a frame rate that looks like a path, and that metadata values are dropped.</summary>
    [Fact]
    public void Redact_OptionValuesAndMetadata_AreKeptOrDropped()
    {
        // Arrange
        var arguments = new[] { "-i", "a.mkv", "-r", "24000/1001", "-pix_fmt", "yuv420p", "-metadata", "title=Dr. No", "-b:v", "2M", "out.mp4" };

        // Act
        var line = ArgumentRedactor.Redact(arguments);

        // Assert
        line.Should().Be("-i <input> -r 24000/1001 -pix_fmt yuv420p -metadata <metadata> -b:v 2M <output>.mp4");
        line.Should().NotContain("Dr. No");
    }

    /// <summary>Verifies that a Windows path is replaced as a path, and that a pipe output keeps its name.</summary>
    [Fact]
    public void Redact_WindowsPathAndPipe_AreReplaced()
    {
        // Arrange
        var arguments = new[] { "-i", "D:\\Filmovi\\film.mkv", "-f", "matroska", "pipe:1" };

        // Act
        var line = ArgumentRedactor.Redact(arguments);

        // Assert
        line.Should().Be("-i <input> -f matroska pipe:1");
    }
}
