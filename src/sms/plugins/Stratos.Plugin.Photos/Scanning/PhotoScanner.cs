// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;

namespace Stratos.Plugin.Photos.Scanning;

/// <summary>Discovers a photo library: every folder is entered, every picture and video is resolved, anything else is skipped.</summary>
internal sealed class PhotoScanner : IMediaScanner
{
    /// <inheritdoc/>
    public MediaType MediaType => MediaType.Photo;

    /// <inheritdoc/>
    public ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var decision = IsHidden(entry.Name) ? ScanDecision.Skip
            : entry.IsDirectory ? ScanDecision.Descend
            : PhotoFileTypes.IsPhotoFile(entry.Name) ? ScanDecision.Resolve
            : ScanDecision.Skip;
        return ValueTask.FromResult(decision);
    }

    // Hidden entries, macOS resource forks, the folders NAS systems keep their own files in (Synology's thumbnails in
    // @eaDir), and phone thumbnail folders.
    private static bool IsHidden(string name) =>
        name.StartsWith('.')
        || name.Equals("@eaDir", StringComparison.OrdinalIgnoreCase)
        || name.Equals("#recycle", StringComparison.OrdinalIgnoreCase)
        || name.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase)
        || name.Equals("lost+found", StringComparison.OrdinalIgnoreCase)
        || name.Equals(".thumbnails", StringComparison.OrdinalIgnoreCase);
}
