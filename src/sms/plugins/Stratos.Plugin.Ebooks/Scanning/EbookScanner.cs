// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;

namespace Stratos.Plugin.Ebooks.Scanning;

/// <summary>Discovers an ebook library: every folder is entered, every EPUB and PDF is resolved, anything else is skipped.</summary>
internal sealed class EbookScanner : IMediaScanner
{
    /// <inheritdoc/>
    public MediaType MediaType => MediaType.Ebook;

    /// <inheritdoc/>
    public ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var decision = IsHidden(entry.Name) ? ScanDecision.Skip
            : entry.IsDirectory ? ScanDecision.Descend
            : EbookFileTypes.GetFormat(entry.Name) is not null ? ScanDecision.Resolve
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
