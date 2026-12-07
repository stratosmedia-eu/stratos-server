// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Video.Naming;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Video.Scanning;

/// <summary>
/// Decides, entry by entry and without touching the file system, what the library walk does with a video library:
/// descend into folders, resolve video files, skip everything else.
/// </summary>
/// <remarks>
/// Skipped: hidden and system folders and files (<c>.</c>, <c>@eaDir</c>, <c>#recycle</c>, <c>$RECYCLE.BIN</c>,
/// <c>lost+found</c>), extras folders and files (trailers, featurettes, samples, …) and files that are not video.
/// A disc folder (<c>VIDEO_TS</c>, <c>BDMV</c>) is <b>resolved as a folder</b>: it is one item, and its inner files are
/// never listed. A disc folder with no parent folder (directly in the root) has no name to give a movie and is skipped.
/// </remarks>
internal sealed class VideoScanner : IMediaScanner
{
    /// <inheritdoc/>
    public MediaType MediaType => MediaType.Video;

    /// <inheritdoc/>
    public ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return ValueTask.FromResult(Decide(entry));
    }

    /// <summary>Gets whether a folder name is a disc layout (<c>VIDEO_TS</c> or <c>BDMV</c>).</summary>
    /// <param name="name">The folder name.</param>
    /// <returns><c>true</c> for a DVD or Blu-ray folder.</returns>
    internal static bool IsDiscFolder(string name) =>
        name.Equals("VIDEO_TS", StringComparison.OrdinalIgnoreCase) || name.Equals("BDMV", StringComparison.OrdinalIgnoreCase);

    private static ScanDecision Decide(ScanEntry entry)
    {
        // Naming expressions intentionally do not parse paths beyond their bounded input length. Skip the entry
        // here as well, so an over-long media path is an explicit scanner decision instead of a silent no-match.
        if (entry.Path.Length > NamingRegex.MaxInputLength)
        {
            return ScanDecision.Skip;
        }

        var segments = entry.Path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || IsHidden(entry.Name))
        {
            return ScanDecision.Skip;
        }

        // A home-video library has no extras or discs: every folder is entered and every video file is a recording.
        if (entry.Content == LibraryContent.HomeVideos)
        {
            return entry.IsDirectory ? ScanDecision.Descend : VideoFileTypes.IsVideoFile(entry.Name) ? ScanDecision.Resolve : ScanDecision.Skip;
        }

        if (entry.IsDirectory)
        {
            if (IsDiscFolder(entry.Name))
            {
                return segments.Length > 1 ? ScanDecision.Resolve : ScanDecision.Skip;
            }

            return ExtraDetector.Detect(entry.Path, isDirectory: true) is null ? ScanDecision.Descend : ScanDecision.Skip;
        }

        return VideoFileTypes.IsVideoFile(entry.Name) && ExtraDetector.Detect(entry.Path, isDirectory: false) is null
            ? ScanDecision.Resolve
            : ScanDecision.Skip;
    }

    private static bool IsHidden(string name) =>
        name.StartsWith('.')
        || name.Equals("@eaDir", StringComparison.OrdinalIgnoreCase)
        || name.Equals("#recycle", StringComparison.OrdinalIgnoreCase)
        || name.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase)
        || name.Equals("lost+found", StringComparison.OrdinalIgnoreCase);
}
