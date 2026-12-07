// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;

namespace Stratos.Plugin.Podcasts.Scanning;

/// <summary>
/// The scanner of a podcast library: it skips everything. A podcast library's items come from feeds, not from its
/// folders, and the files in its root are the downloads the plugin made itself (POD-02), which it already knows.
/// </summary>
/// <remarks>
/// Skipping matters beyond speed: a scan that removed a file would also delete the library's items without a file and
/// without children (<c>DeleteEmptyContainersAsync</c>), which are exactly the episodes not yet downloaded. A scan that
/// indexes nothing removes nothing.
/// </remarks>
internal sealed class PodcastScanner : IMediaScanner
{
    /// <inheritdoc/>
    public MediaType MediaType => MediaType.Podcast;

    /// <inheritdoc/>
    public ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return ValueTask.FromResult(ScanDecision.Skip);
    }
}
