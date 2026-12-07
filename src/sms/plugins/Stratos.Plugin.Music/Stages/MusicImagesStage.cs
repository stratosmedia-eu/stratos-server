// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Grouping;
using Stratos.Plugin.Music.Metadata.MusicBrainz;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Music.Stages;

/// <summary>
/// The images stage of a music library (MUS-02): gives an album its cover, the picture embedded in one of its tracks
/// first, else an image file in the album's folder (<c>cover.jpg</c>, <c>folder.jpg</c>, …), else the front cover of its
/// MusicBrainz release (or release group) at the Cover Art Archive (MUS-03). Stored in VID-04's image store; the pixels
/// stay in the file, or in the download cache.
/// </summary>
/// <remarks>An album that has a cover keeps it. The archive is asked once per album and scan.</remarks>
/// <param name="images">The image records.</param>
/// <param name="ingestor">Reads an image and makes its record; downloads go through the SSRF-guarded client.</param>
/// <param name="rootResolver">Turns a root into a storage root with its logon.</param>
/// <param name="storageProviders">The storage providers, one per kind of root.</param>
/// <param name="store">The music tables (the album's MusicBrainz IDs).</param>
/// <param name="musicBrainz">The MusicBrainz settings (is the archive switched on, its address).</param>
internal sealed class MusicImagesStage(
    IItemImageStore images,
    IImageIngestor ingestor,
    IStorageRootResolver rootResolver, IEnumerable<IStorageProvider> storageProviders,
    IMusicStore store,
    MusicBrainzClient musicBrainz) : IScanStage
{
    /// <summary>The names of cover files, in order of preference (any of the extensions below).</summary>
    public static readonly IReadOnlyList<string> CoverNames = ["cover", "folder", "front", "album", "albumart"];

    private static readonly string[] _imageExtensions = [".jpg", ".jpeg", ".png", ".webp"];

    private readonly HashSet<Guid> _askedArchive = [];

    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.FetchingImages;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(item);
        if (library.MediaType != MediaType.Music || item.Kind != ItemKind.Track || item.RootId is not { } rootId || item.Path is not { } path
            || item.ParentId is not { } albumId)
        {
            return Result.Success();
        }

        if ((await images.ListAsync(albumId, cancellationToken).ConfigureAwait(false)).Any(image => image.Type == ImageType.Primary))
        {
            return Result.Success();
        }

        var embedded = await ingestor.IngestAsync(albumId, ImageType.Primary, 0, ImageSource.Embedded, rootId, path, cancellationToken).ConfigureAwait(false);
        if (embedded.IsSuccess)
        {
            await images.ReplaceAsync(albumId, [embedded.Value], cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        if (StorageErrors.IsOffline(embedded.Error))
        {
            return embedded.Error;
        }

        var cover = await FindCoverFileAsync(library, rootId, path, cancellationToken).ConfigureAwait(false);
        if (cover.IsFailure)
        {
            return cover.Error;
        }

        if (cover.Value.Path is { } location)
        {
            var local = await ingestor.IngestAsync(albumId, ImageType.Primary, 0, ImageSource.Local, rootId, location, cancellationToken).ConfigureAwait(false);
            if (local.IsSuccess)
            {
                await images.ReplaceAsync(albumId, [local.Value], cancellationToken).ConfigureAwait(false);
                return Result.Success();
            }

            if (StorageErrors.IsOffline(local.Error))
            {
                return local.Error;
            }
        }

        await TryCoverArtArchiveAsync(albumId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Gets the Cover Art Archive address of an album's front cover (500 px), or <c>null</c> without MusicBrainz IDs.</summary>
    /// <param name="baseUrl">The archive's address.</param>
    /// <param name="releaseId">The release ID.</param>
    /// <param name="releaseGroupId">The release group ID.</param>
    /// <returns>The https address, the release's when known, else the release group's.</returns>
    internal static string? CoverArtAddress(string baseUrl, Guid? releaseId, Guid? releaseGroupId)
    {
        if (!MusicBrainzClient.TryGetHttpsUri(baseUrl, out var root))
        {
            return null;
        }

        return releaseId is { } release ? new Uri(root, $"release/{release:D}/front-500").AbsoluteUri
            : releaseGroupId is { } group ? new Uri(root, $"release-group/{group:D}/front-500").AbsoluteUri
            : null;
    }

    // The archive is the last resort and never a reason to retry: no cover there is a normal answer.
    private async Task TryCoverArtArchiveAsync(Guid albumId, CancellationToken cancellationToken)
    {
        if (!musicBrainz.IsEnabled || !musicBrainz.Options.CoverArt || !_askedArchive.Add(albumId)
            || await store.GetAlbumAsync(albumId, cancellationToken).ConfigureAwait(false) is not { } details
            || CoverArtAddress(musicBrainz.Options.CoverArtUrl, details.MusicBrainzReleaseId, details.MusicBrainzReleaseGroupId) is not { } address)
        {
            return;
        }

        var remote = await ingestor.IngestAsync(albumId, ImageType.Primary, 0, ImageSource.Remote, null, address, cancellationToken).ConfigureAwait(false);
        if (remote.IsSuccess)
        {
            await images.ReplaceAsync(albumId, [remote.Value], cancellationToken).ConfigureAwait(false);
        }
    }

    // The best cover file in the track's folder, or in the album folder above a disc folder ("CD1").
    private async Task<Result<CoverFile>> FindCoverFileAsync(Library library, Guid rootId, string trackPath, CancellationToken cancellationToken)
    {
        var root = library.Roots.FirstOrDefault(each => each.Id == rootId);
        var provider = root is null ? null : storageProviders.FirstOrDefault(each => each.Kind == root.Kind);
        if (root is null || provider is null)
        {
            return MusicErrors.RootMissing;
        }

        var trackFolder = Parent(trackPath);
        var albumFolder = AlbumFolder.Parse(trackPath).Path;
        foreach (var folder in trackFolder == albumFolder ? [trackFolder] : new[] { trackFolder, albumFolder })
        {
            var listing = await provider.ListAsync(await rootResolver.ResolveAsync(root, cancellationToken).ConfigureAwait(false), folder, cancellationToken).ConfigureAwait(false);
            if (listing.IsFailure)
            {
                if (StorageErrors.IsOffline(listing.Error))
                {
                    return listing.Error;
                }

                continue;
            }

            var best = listing.Value
                .Where(entry => !entry.IsDirectory && _imageExtensions.Contains(Path.GetExtension(entry.Name), StringComparer.OrdinalIgnoreCase))
                .Select(entry => (entry.Path, Rank: IndexOf(Path.GetFileNameWithoutExtension(entry.Name))))
                .Where(candidate => candidate.Rank >= 0)
                .OrderBy(candidate => candidate.Rank)
                .ThenBy(candidate => candidate.Path, StringComparer.Ordinal)
                .FirstOrDefault();
            if (best.Path is not null)
            {
                return new CoverFile(best.Path);
            }
        }

        return new CoverFile(null);
    }

    private static int IndexOf(string name)
    {
        for (var index = 0; index < CoverNames.Count; index++)
        {
            if (string.Equals(CoverNames[index], name, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    // A found cover file, or none (a Result cannot hold null).
    private sealed record CoverFile(string? Path);

    private static string Parent(string path)
    {
        var cut = path.LastIndexOf(StoragePath.Separator);
        return cut < 0 ? StoragePath.Root : path[..cut];
    }
}
