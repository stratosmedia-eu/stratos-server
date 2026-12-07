// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using Microsoft.Extensions.Logging;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Lyrics;
using Stratos.Plugin.Music.Metadata.Lrclib;
using Stratos.Plugin.Music.Tags;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Music.Stages;

/// <summary>
/// The lyrics part of a music library's metadata stage (MUS-05): a <c>.lrc</c> (or <c>.txt</c>) file with the track's name
/// first, then the lyrics in the track's tags, then LRCLIB when the server admin has switched it on. Synced lyrics are
/// kept as LRC with their plain words beside them.
/// </summary>
/// <remarks>
/// It runs when a track is new or its file changed. LRCLIB's "no lyrics" is remembered and asked again after
/// <see cref="LrclibOptions.NotFoundRecheck"/>; while LRCLIB is off, nothing is remembered, so switching it on asks at
/// the next full scan.
/// </remarks>
/// <param name="items">Loads albums.</param>
/// <param name="store">The music tables.</param>
/// <param name="tags">Reads tags.</param>
/// <param name="rootResolver">Turns a root into a storage root with its logon.</param>
/// <param name="storageProviders">The storage providers, one per kind of root.</param>
/// <param name="lrclib">The LRCLIB client.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The log.</param>
internal sealed partial class LyricsStage(
    IMediaItemRepository items,
    IMusicStore store,
    ITagReader tags,
    IStorageRootResolver rootResolver, IEnumerable<IStorageProvider> storageProviders,
    LrclibClient lrclib,
    TimeProvider time,
    ILogger<LyricsStage> logger) : IScanStage
{
    /// <summary>The largest lyrics file read, in bytes.</summary>
    public const int MaxSidecarBytes = 256 * 1024;

    private static readonly string[] _sidecarExtensions = [".lrc", ".txt"];

    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.FetchingMetadata;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(item);
        if (library.MediaType != MediaType.Music || item.Kind != ItemKind.Track || item.RootId is not { } rootId || item.Path is not { } path)
        {
            return Result.Success();
        }

        var root = library.Roots.FirstOrDefault(each => each.Id == rootId);
        var provider = root is null ? null : storageProviders.FirstOrDefault(each => each.Kind == root.Kind);
        if (root is null || provider is null)
        {
            return MusicErrors.RootMissing;
        }

        var storageRoot = await rootResolver.ResolveAsync(root, cancellationToken).ConfigureAwait(false);
        var now = time.GetUtcNow();
        var local = await ReadSidecarAsync(provider, storageRoot, item.Id, path, now, cancellationToken).ConfigureAwait(false);
        if (local.IsFailure)
        {
            return local.Error;
        }

        if (local.Value.Lyrics is null)
        {
            local = await ReadEmbeddedAsync(provider, storageRoot, item.Id, path, now, cancellationToken).ConfigureAwait(false);
            if (local.IsFailure)
            {
                return local.Error;
            }
        }

        if (local.Value.Lyrics is { } found)
        {
            await store.SaveLyricsAsync(found, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        var known = await store.GetLyricsAsync(item.Id, cancellationToken).ConfigureAwait(false);
        if (!lrclib.IsEnabled)
        {
            // Lyrics from a file that is gone are forgotten; "none" waits for nobody, so LRCLIB asks as soon as it is on.
            if (known is { Source: LyricsSource.Sidecar or LyricsSource.Embedded })
            {
                await store.SaveLyricsAsync(TrackLyrics.NotFound(item.Id, DateTimeOffset.UnixEpoch), cancellationToken).ConfigureAwait(false);
            }

            return Result.Success();
        }

        if (known is { Source: LyricsSource.Lrclib } || (known is { Source: LyricsSource.None } && known.CheckedAt + lrclib.Options.NotFoundRecheck > now))
        {
            return Result.Success();
        }

        return await AskLrclibAsync(item, now, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result> AskLrclibAsync(MediaItem track, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var details = await store.GetTrackAsync(track.Id, cancellationToken).ConfigureAwait(false);
        var album = track.ParentId is { } albumId ? await items.GetByIdAsync(albumId, cancellationToken).ConfigureAwait(false) : null;
        var albumDetails = album is null ? null : await store.GetAlbumAsync(album.Id, cancellationToken).ConfigureAwait(false);
        var artist = details?.ArtistCredit ?? albumDetails?.AlbumArtist;
        if (artist is null)
        {
            return Result.Success();
        }

        var answer = await lrclib.GetAsync(track.Title, artist, album?.Title, track.DurationMs, cancellationToken).ConfigureAwait(false);
        if (answer.IsUnavailable)
        {
            LogUnavailable(track.Title, answer.Reason);
            return MusicErrors.LyricsUnavailable;
        }

        var lyrics = answer.Value switch
        {
            { Instrumental: true } => new TrackLyrics(track.Id, LyricsSource.Lrclib, [], null, true, now),
            { } record => TrackLyrics.FromText(track.Id, LyricsSource.Lrclib, record.SyncedLyrics, now)
                ?? TrackLyrics.FromText(track.Id, LyricsSource.Lrclib, record.PlainLyrics, now),
            null => null,
        };
        await store.SaveLyricsAsync(lyrics ?? TrackLyrics.NotFound(track.Id, now), cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    // "01 Song.flac" → "01 Song.lrc", then "01 Song.txt".
    private static async Task<Result<Found>> ReadSidecarAsync(IStorageProvider provider, StorageRoot root, Guid trackId, string path, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var extension in _sidecarExtensions)
        {
            var sidecar = Path.ChangeExtension(path, extension);
            var stat = await provider.StatAsync(root, sidecar, cancellationToken).ConfigureAwait(false);
            if (stat.IsFailure)
            {
                if (StorageErrors.IsOffline(stat.Error))
                {
                    return stat.Error;
                }

                continue;
            }

            if (stat.Value.IsDirectory || stat.Value.Size > MaxSidecarBytes)
            {
                continue;
            }

            var opened = await provider.OpenReadAsync(root, sidecar, cancellationToken).ConfigureAwait(false);
            if (opened.IsFailure)
            {
                return StorageErrors.IsOffline(opened.Error) ? opened.Error : new Found(null);
            }

            await using (opened.Value.ConfigureAwait(false))
            {
                // UTF-8 (a byte order mark of UTF-16 is honoured); invalid bytes become U+FFFD instead of failing.
                using var reader = new StreamReader(opened.Value, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                var text = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
                if (TrackLyrics.FromText(trackId, LyricsSource.Sidecar, text, now) is { } lyrics)
                {
                    return new Found(lyrics);
                }
            }
        }

        return new Found(null);
    }

    private async Task<Result<Found>> ReadEmbeddedAsync(IStorageProvider provider, StorageRoot root, Guid trackId, string path, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var opened = await provider.OpenReadAsync(root, path, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return StorageErrors.IsOffline(opened.Error) ? opened.Error : new Found(null);
        }

        await using (opened.Value.ConfigureAwait(false))
        {
            try
            {
                var read = await tags.ReadAsync(opened.Value, path, cancellationToken).ConfigureAwait(false);
                return new Found(TrackLyrics.FromText(trackId, LyricsSource.Embedded, read.Lyrics, now));
            }
            catch (IOException)
            {
                return MusicErrors.FileUnreadable;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "LRCLIB could not be asked about the track {Track}: {Reason}. The track is retried later.")]
    private partial void LogUnavailable(string track, string? reason);

    // Lyrics found in a file, or none (a Result cannot hold null).
    private sealed record Found(TrackLyrics? Lyrics);
}
