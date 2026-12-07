// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Video.Naming;
using Stratos.Sdk;

namespace Stratos.Plugin.Video.Metadata.Local;

/// <summary>
/// Describes a movie, series, season, or episode from the files next to it: the Kodi <c>.nfo</c> and local
/// artwork. It reads only through <see cref="IStorageProvider"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which files.</b> A movie: <c>&lt;file&gt;.nfo</c>, else <c>movie.nfo</c> (when the folder holds exactly one
/// video file), plus <c>&lt;file&gt;-poster.jpg</c> and <c>poster.jpg</c> in its folder. A series: <c>tvshow.nfo</c>
/// and the artwork in its folder. A season: <c>season.nfo</c> in its folder and season artwork in the series folder.
/// An episode: <c>&lt;file&gt;.nfo</c> and <c>&lt;file&gt;-thumb.jpg</c> (the folder's artwork belongs to the series).
/// </para>
/// <para>
/// <b>Merging is not done here.</b> The result is the local data alone. <see cref="Priority"/> is lower than
/// the TMDb provider's so that a later merge step lets local fields win over remote ones, field by field, and
/// takes remote data only where a local field is empty.
/// </para>
/// </remarks>
internal sealed class LocalMetadataProvider(ILibraryRepository libraries, IStorageRootResolver rootResolver, IEnumerable<IStorageProvider> storageProviders) : IMetadataProvider
{
    /// <summary>The key of the source.</summary>
    public const string ProviderName = "local";

    /// <inheritdoc/>
    public string Name => ProviderName;

    /// <inheritdoc/>
    public MediaType MediaType => MediaType.Video;

    /// <summary>Gets the priority: before remote providers (TMDb is 200); local data wins a field.</summary>
    public int Priority => 100;

    /// <inheritdoc/>
    public bool Supports(ItemKind kind) =>
        kind == ItemKind.Movie || kind == ItemKind.Series || kind == ItemKind.Season || kind == ItemKind.Episode;

    /// <inheritdoc/>
    public async Task<MetadataResult> GetMetadataAsync(MetadataRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var kind = request.Item.Kind;
        if (!Supports(kind) || request.RootId is not { } rootId || request.Path is not { } path || !StoragePath.IsValid(path))
        {
            return MetadataResult.NotFound();
        }

        var libraryRoot = await libraries.GetRootAsync(rootId, cancellationToken).ConfigureAwait(false);
        var provider = libraryRoot is null ? null : storageProviders.FirstOrDefault(candidate => candidate.Kind == libraryRoot.Kind);
        if (libraryRoot is null || provider is null)
        {
            return MetadataResult.NotFound();
        }

        var root = await rootResolver.ResolveAsync(libraryRoot, cancellationToken).ConfigureAwait(false);
        var isFolder = kind == ItemKind.Series || kind == ItemKind.Season;
        string directory;
        string? baseName = null;
        if (isFolder)
        {
            directory = path;
        }
        else
        {
            var stat = await provider.StatAsync(root, path, cancellationToken).ConfigureAwait(false);
            if (stat.IsFailure)
            {
                return Fail(stat.Error);
            }

            if (stat.Value.IsDirectory)
            {
                directory = path;
                baseName = StoragePath.GetName(path);
            }
            else
            {
                var name = StoragePath.GetName(path);
                directory = path.Length > name.Length ? path[..(path.Length - name.Length - 1)] : StoragePath.Root;
                baseName = Path.GetFileNameWithoutExtension(name);
            }
        }

        int? seasonNumber = null;
        string? seriesDirectory = null;
        if (kind == ItemKind.Season)
        {
            var folderName = StoragePath.GetName(directory);
            seriesDirectory = directory.Length > folderName.Length
                ? directory[..(directory.Length - folderName.Length - 1)]
                : StoragePath.Root;
            seasonNumber = request.Item.IndexNumber
                ?? SeasonFolderParser.GetSeasonNumber(directory, seriesDirectory, supportSpecialAliases: true, supportNumericSeasonFolders: true);
        }

        var listing = await provider.ListAsync(root, directory, cancellationToken).ConfigureAwait(false);
        if (listing.IsFailure)
        {
            return Fail(listing.Error);
        }

        var entries = listing.Value;
        string? nfoRoot = null;
        string[] candidates = [];
        if (kind == ItemKind.Movie)
        {
            nfoRoot = "movie";
            var isSingleVideo = entries.Count(entry => !entry.IsDirectory && VideoFileTypes.IsVideoFile(entry.Name)) == 1;
            candidates = isSingleVideo && baseName is { Length: > 0 }
                ? [$"{baseName}.nfo", "movie.nfo"]
                : baseName is { Length: > 0 }
                    ? [$"{baseName}.nfo"]
                    : isSingleVideo ? ["movie.nfo"] : [];
        }
        else if (kind == ItemKind.Series)
        {
            nfoRoot = "tvshow";
            candidates = ["tvshow.nfo"];
        }
        else if (kind == ItemKind.Season)
        {
            nfoRoot = "season";
            candidates = ["season.nfo"];
        }
        else if (kind == ItemKind.Episode)
        {
            nfoRoot = "episodedetails";
            candidates = baseName is { Length: > 0 } ? [$"{baseName}.nfo"] : [];
        }

        ItemMetadata? nfo = null;
        if (nfoRoot is not null)
        {
            foreach (var candidate in candidates)
            {
                var entry = entries.FirstOrDefault(entry => !entry.IsDirectory && string.Equals(entry.Name, candidate, StringComparison.OrdinalIgnoreCase));
                if (entry is null)
                {
                    continue;
                }

                int? nfoSeasonNumber;
                (nfo, nfoSeasonNumber) = await ReadNfoAsync(provider, root, entry, nfoRoot, cancellationToken).ConfigureAwait(false);
                if (seasonNumber is null && nfoSeasonNumber is not null)
                {
                    seasonNumber = nfoSeasonNumber;
                }

                if (nfo is not null)
                {
                    break;
                }
            }
        }

        IReadOnlyList<StorageEntry>? seriesEntries = null;
        if (kind == ItemKind.Season && seriesDirectory is not null && seriesDirectory != directory)
        {
            var seriesListing = await provider.ListAsync(root, seriesDirectory, cancellationToken).ConfigureAwait(false);
            if (seriesListing.IsSuccess)
            {
                seriesEntries = seriesListing.Value;
            }
        }

        var images = kind == ItemKind.Season
            ? LocalArtwork.FindSeason(entries, seriesEntries, seasonNumber)
            : LocalArtwork.Find(entries, baseName, includeFolderNames: kind != ItemKind.Episode);

        if (nfo is null && images.Count == 0)
        {
            return MetadataResult.NotFound();
        }

        return MetadataResult.Found((nfo ?? ItemMetadata.Empty) with { Images = images });
    }

    // A missing path is "no local data"; a share that cannot be reached is a reason to try again later.
    private static MetadataResult Fail(Error error) =>
        error.Kind is ErrorKind.NotFound or ErrorKind.Validation
            ? MetadataResult.NotFound()
            : MetadataResult.Unavailable(error.Message);

    private static async Task<(ItemMetadata? Metadata, int? SeasonNumber)> ReadNfoAsync(
        IStorageProvider provider,
        StorageRoot root,
        StorageEntry entry,
        string nfoRoot,
        CancellationToken cancellationToken)
    {
        if (entry.Size is <= 0 or > NfoReader.MaxBytes)
        {
            return (null, null);
        }

        var opened = await provider.OpenReadAsync(root, entry.Path, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return (null, null);
        }

        await using var stream = opened.Value;
        var buffer = new byte[NfoReader.MaxBytes + 1];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            length += read;
        }

        var metadata = NfoReader.Read(buffer.AsSpan(0, length), nfoRoot, out var seasonNumber);
        return (metadata, seasonNumber);
    }
}
