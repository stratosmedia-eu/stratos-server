// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;

namespace Stratos.Plugin.Music.Scanning;

/// <summary>
/// Resolves an audio file to a track from its name alone. The album is not decided here: the tags stage reads the file
/// and files the track under its album (MUS-02), because a name cannot tell two albums of one title apart.
/// </summary>
internal sealed class MusicItemResolver : IItemResolver
{
    /// <inheritdoc/>
    public MediaType MediaType => MediaType.Music;

    /// <inheritdoc/>
    public ValueTask<ItemResolution?> ResolveAsync(ScanEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.IsDirectory || !AudioFileTypes.IsAudioFile(entry.Name))
        {
            return ValueTask.FromResult<ItemResolution?>(null);
        }

        var name = TrackFileName.Parse(entry.Name);
        return ValueTask.FromResult<ItemResolution?>(new ItemResolution(new ItemIdentity(ItemKind.Track, name.Title) { IndexNumber = name.TrackNumber }));
    }
}
