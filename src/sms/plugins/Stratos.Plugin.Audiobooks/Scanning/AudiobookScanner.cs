// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;

namespace Stratos.Plugin.Audiobooks.Scanning;

/// <summary>Discovers an audiobook library: every folder is entered, every audio file is resolved, anything else is skipped.</summary>
internal sealed class AudiobookScanner : IMediaScanner
{
    /// <inheritdoc/>
    public MediaType MediaType => MediaType.Audiobook;

    /// <inheritdoc/>
    public ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var decision = IsHidden(entry.Name) ? ScanDecision.Skip
            : entry.IsDirectory ? ScanDecision.Descend
            : AudiobookFileTypes.IsAudioFile(entry.Name) ? ScanDecision.Resolve
            : ScanDecision.Skip;
        return ValueTask.FromResult(decision);
    }

    // Hidden entries, macOS resource forks ("._01.mp3"), and the folders NAS systems keep their own files in.
    private static bool IsHidden(string name) =>
        name.StartsWith('.')
        || name.Equals("@eaDir", StringComparison.OrdinalIgnoreCase)
        || name.Equals("#recycle", StringComparison.OrdinalIgnoreCase)
        || name.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase)
        || name.Equals("lost+found", StringComparison.OrdinalIgnoreCase);
}
