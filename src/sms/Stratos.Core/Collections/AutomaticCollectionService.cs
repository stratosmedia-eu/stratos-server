// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Ids;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries;
using Stratos.Sdk;
using Stratos.Sdk.Collections;

namespace Stratos.Core.Collections;

/// <summary>
/// Creates and fills the automatic collections of a library (COLL-02): one server collection per group a
/// <see cref="ICollectionSource"/> reports, once at least <see cref="LibraryCollectionSettings.MinTitles"/> titles of the
/// library belong to it. Running it again changes nothing that is already right.
/// </summary>
/// <remarks>
/// <para>
/// <b>What a person's edits mean.</b> A title removed by hand is never put back (the collection remembers the exclusion),
/// a title added by hand stays, a rename, a description and a manual order stay: an existing collection only gets the
/// missing automatic titles at the end. A title that left the library left the collection with it (the database cascades).
/// </para>
/// <para>
/// <b>Several libraries.</b> A collection is one per source key, across libraries (films of one franchise in two libraries
/// are one collection); each library adds its own titles, and counts toward the minimum on its own.
/// </para>
/// </remarks>
/// <param name="sources">The sources; those that apply to the library are asked.</param>
/// <param name="collections">The collections.</param>
/// <param name="store">The library's switches and the artwork of collections.</param>
/// <param name="ingestor">Reads a picture and describes it.</param>
/// <param name="ids">Creates identifiers.</param>
/// <param name="time">The clock.</param>
public sealed class AutomaticCollectionService(
    IEnumerable<ICollectionSource> sources,
    ICollectionAutomationStore store,
    ICollectionRepository collections,
    IImageIngestor ingestor,
    IIdGenerator ids,
    TimeProvider time)
{
    /// <summary>Brings the automatic collections of a library up to date.</summary>
    /// <param name="library">The library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How many collections were created or got titles added.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="library"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<int> ReconcileAsync(Library library, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        var switches = await store.GetSettingsAsync(library.Id, cancellationToken).ConfigureAwait(false);
        if (switches is not { Automatic: true })
        {
            return 0;
        }

        var changed = 0;
        foreach (var source in sources.Where(each => each.Applies(library)))
        {
            foreach (var group in await source.ListGroupsAsync(library, cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var key = new CollectionSource(source.Kind, group.Key);
                var existing = await collections.FindBySourceAsync(key, cancellationToken).ConfigureAwait(false);
                if (existing is null)
                {
                    if (group.ItemIds.Count >= switches.MinTitles && await CreateAsync(source, key, group, cancellationToken).ConfigureAwait(false))
                    {
                        changed++;
                    }
                }
                else if (AddMissing(existing, group))
                {
                    await collections.UpdateAsync(existing, cancellationToken).ConfigureAwait(false);
                    changed++;
                }
            }
        }

        return changed;
    }

    // The titles of the group that the collection lacks and no person removed, at the end.
    private bool AddMissing(Collection collection, CollectionGroup group)
    {
        var excluded = collection.Exclusions.Select(each => each.ItemId).ToHashSet();
        var before = collection.Items.Count;
        var added = collection.AddItems([.. group.ItemIds.Where(id => !excluded.Contains(id))], null, isAutomatic: true, time.GetUtcNow());
        return added.IsSuccess && collection.Items.Count > before;
    }

    private async Task<bool> CreateAsync(ICollectionSource source, CollectionSource key, CollectionGroup group, CancellationToken cancellationToken)
    {
        var description = await source.DescribeAsync(group.Key, cancellationToken).ConfigureAwait(false);
        if (description is null)
        {
            return false;
        }

        var now = time.GetUtcNow();
        var created = Collection.Create(ids.NewId(), null, description.Name, null, description.Overview, CollectionOrder.Release, key, now);
        if (created.IsFailure || created.Value.AddItems(group.ItemIds, null, isAutomatic: true, now).IsFailure)
        {
            return false;
        }

        var collection = created.Value;
        await collections.AddAsync(collection, cancellationToken).ConfigureAwait(false);
        await StoreArtworkAsync(collection.Id, description, cancellationToken).ConfigureAwait(false);
        return true;
    }

    private async Task StoreArtworkAsync(Guid collectionId, CollectionDescription description, CancellationToken cancellationToken)
    {
        List<ItemImage> images = [];
        foreach (var (type, url) in new[] { (ImageType.Primary, description.PosterUrl), (ImageType.Backdrop, description.BackdropUrl) })
        {
            if (url is null)
            {
                continue;
            }

            var ingested = await ingestor.IngestAsync(collectionId, type, 0, ImageSource.Remote, null, url, cancellationToken).ConfigureAwait(false);
            if (ingested.IsSuccess)
            {
                images.Add(ingested.Value);
            }
        }

        if (images.Count > 0)
        {
            await store.ReplaceImagesAsync(collectionId, images, cancellationToken).ConfigureAwait(false);
        }
    }
}
