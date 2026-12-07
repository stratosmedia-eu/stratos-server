// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Video.Images;

/// <summary>
/// The images phase of the scan for video libraries (VID-04): asks the metadata providers for an item's artwork, reads
/// what it picks (size, BlurHash), and stores the records.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which images.</b> Providers are asked in priority order, so local artwork (<c>poster.jpg</c>, <c>fanart.jpg</c>) comes before
/// TMDb's. One primary, one logo, one thumb, and up to <see cref="MaxBackdrops"/> backdrops are kept. An outside image is
/// downloaded only for a role the library's own files do not fill, so TMDb is never asked for more than a handful of
/// pictures per item.
/// </para>
/// <para>
/// <b>Containers.</b> Series and seasons have no file, so no scan phase is queued for them. When an episode is handled,
/// its season and series get their artwork too (once per scan run), from the folders above the episode's file.
/// </para>
/// <para>
/// <b>Failures.</b> A share that cannot be reached fails the phase for the item (it is retried with a growing wait). A file
/// that is not a picture, a missing file, a failed download, or a provider without a key is skipped for that image only.
/// </para>
/// </remarks>
/// <param name="items">Loads the item's parents.</param>
/// <param name="providers">Every metadata provider; the ones for video are used.</param>
/// <param name="store">The image records.</param>
/// <param name="ingestor">Reads an image and describes it.</param>
/// <param name="refresh">The items an admin asked to look up again (GAPS #101); a container with images is fetched again too.</param>
internal sealed class VideoImagesStage(
    IMediaItemRepository items,
    IEnumerable<IMetadataProvider> providers,
    IItemImageStore store,
    IImageIngestor ingestor,
    MetadataRefreshRequests refresh) : IScanStage
{
    /// <summary>Gets the most backdrops an item keeps.</summary>
    public const int MaxBackdrops = 3;

    private readonly HashSet<Guid> _handled = [];

    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.FetchingImages;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(item);
        // Home videos are never looked up anywhere, not even for artwork (HOMEVID): no provider is asked about them.
        if (library.MediaType != MediaType.Video || library.Content == LibraryContent.HomeVideos)
        {
            refresh.Complete(item.Id);
            return Result.Success();
        }

        var result = await FetchAsync(item, item.Path, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure || item.Kind != ItemKind.Episode || item.Path is not { } path)
        {
            return result;
        }

        // The folders above the episode's file belong to its season and series.
        var folder = Parent(path);
        var parent = item.ParentId is { } parentId ? await items.GetByIdAsync(parentId, cancellationToken).ConfigureAwait(false) : null;
        if (parent?.Kind == ItemKind.Season)
        {
            var seasonResult = await FetchAsync(parent, folder, cancellationToken, item.RootId).ConfigureAwait(false);
            var series = parent.ParentId is { } seriesId ? await items.GetByIdAsync(seriesId, cancellationToken).ConfigureAwait(false) : null;
            return seasonResult.IsFailure || series is null ? seasonResult : await FetchAsync(series, Parent(folder), cancellationToken, item.RootId).ConfigureAwait(false);
        }

        return parent?.Kind == ItemKind.Series ? await FetchAsync(parent, folder, cancellationToken, item.RootId).ConfigureAwait(false) : result;
    }

    // Finds and stores the images of one item. A container is handled once per run, and not again when it has images.
    // The refresh mark (GAPS #101) is removed on every outcome, so a failed lookup does not repeat on every later scan.
    private async Task<Result> FetchAsync(MediaItem item, string? path, CancellationToken cancellationToken, Guid? rootOfFolder = null)
    {
        var isContainer = rootOfFolder is not null;
        if (isContainer && (!_handled.Add(item.Id) || (!refresh.IsRequested(item.Id) && (await store.ListAsync(item.Id, cancellationToken).ConfigureAwait(false)).Count > 0)))
        {
            return Result.Success();
        }

        try
        {
            return await LookUpAsync(item, path, rootOfFolder ?? item.RootId, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            refresh.Complete(item.Id);
        }
    }

    private async Task<Result> LookUpAsync(MediaItem item, string? path, Guid? rootId, CancellationToken cancellationToken)
    {
        var request = new MetadataRequest(await IdentityAsync(item, cancellationToken).ConfigureAwait(false)) { RootId = rootId, Path = path };
        var candidates = new List<MetadataImage>();
        foreach (var provider in providers.Where(each => each.MediaType == MediaType.Video && each.Supports(item.Kind)).OrderBy(each => each.Priority))
        {
            var answer = await provider.GetMetadataAsync(request, cancellationToken).ConfigureAwait(false);
            if (answer.IsFound)
            {
                candidates.AddRange(answer.Metadata.Images);

                // A local id lets the next provider look up directly (GAPS #27).
                request = request with { Item = request.Item with { ExternalIds = Texts.VideoTextsStage.Union(request.Item.ExternalIds, answer.Metadata.ExternalIds) } };
            }
            else if (answer.Status == MetadataStatus.Unavailable && provider.Name == "local")
            {
                // The share cannot be read now; an outside provider without a key is not a reason to retry.
                return Error.Unexpected("images.localUnavailable", answer.Reason ?? "The files next to the item cannot be read now.");
            }
        }

        var chosen = new List<ItemImage>();
        foreach (var group in candidates.GroupBy(candidate => candidate.Type))
        {
            var limit = group.Key == ImageType.Backdrop ? MaxBackdrops : 1;
            var picks = group.Where(candidate => !candidate.IsRemote).Take(limit).ToList();
            if (picks.Count == 0)
            {
                picks = [.. group.Where(candidate => candidate.IsRemote).Take(limit)];
            }

            foreach (var pick in picks)
            {
                var ingested = await ingestor.IngestAsync(
                    item.Id,
                    pick.Type,
                    chosen.Count(each => each.Type == pick.Type),
                    pick.IsRemote ? ImageSource.Remote : ImageSource.Local,
                    pick.IsRemote ? null : rootId,
                    pick.Location,
                    cancellationToken).ConfigureAwait(false);
                if (ingested.IsSuccess)
                {
                    chosen.Add(ingested.Value);
                }
                else if (StorageErrors.IsOffline(ingested.Error))
                {
                    return ingested.Error;
                }
            }
        }

        await store.ReplaceAsync(item.Id, chosen, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    private async Task<ItemIdentity> IdentityAsync(MediaItem item, CancellationToken cancellationToken)
    {
        var parent = item.ParentId is { } parentId && await items.GetByIdAsync(parentId, cancellationToken).ConfigureAwait(false) is { } found
            ? await IdentityAsync(found, cancellationToken).ConfigureAwait(false)
            : null;
        return new ItemIdentity(item.Kind, item.Title)
        {
            Year = item.Year,
            IndexNumber = item.IndexNumber,
            IndexNumberEnd = item.IndexNumberEnd,
            ExternalIds = new ExternalIdsDto(item.ExternalIds.Values),
            Parent = parent,
        };
    }

    private static string Parent(string path)
    {
        var cut = path.LastIndexOf(StoragePath.Separator);
        return cut < 0 ? StoragePath.Root : path[..cut];
    }
}
