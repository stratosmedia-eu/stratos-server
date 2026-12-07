// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;

namespace Stratos.Plugin.Podcasts.Scanning;

/// <summary>The resolver of a podcast library: no file is an item of its own (see <see cref="PodcastScanner"/>).</summary>
internal sealed class PodcastItemResolver : IItemResolver
{
    /// <inheritdoc/>
    public MediaType MediaType => MediaType.Podcast;

    /// <inheritdoc/>
    public ValueTask<ItemResolution?> ResolveAsync(ScanEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return ValueTask.FromResult<ItemResolution?>(null);
    }
}
