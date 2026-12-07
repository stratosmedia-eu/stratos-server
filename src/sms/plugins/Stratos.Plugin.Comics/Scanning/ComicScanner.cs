// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;

namespace Stratos.Plugin.Comics.Scanning;

/// <summary>Discovers a comics library: every folder is entered, every comic file is resolved, anything else is skipped.</summary>
internal sealed class ComicScanner : IMediaScanner
{
    /// <inheritdoc/>
    public MediaType MediaType => MediaType.Comic;

    /// <inheritdoc/>
    public ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var decision = IsHidden(entry.Name) ? ScanDecision.Skip
            : entry.IsDirectory ? ScanDecision.Descend
            : ComicFileTypes.GetFormat(entry.Name) is not null ? ScanDecision.Resolve
            : ScanDecision.Skip;
        return ValueTask.FromResult(decision);
    }

    // Hidden entries, macOS resource forks, and the folders NAS systems keep their own files in.
    private static bool IsHidden(string name) =>
        name.StartsWith('.')
        || name.Equals("@eaDir", StringComparison.OrdinalIgnoreCase)
        || name.Equals("#recycle", StringComparison.OrdinalIgnoreCase)
        || name.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase)
        || name.Equals("lost+found", StringComparison.OrdinalIgnoreCase);
}
