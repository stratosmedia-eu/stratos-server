// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Scanning;

/// <summary>
/// What the library scan keeps between scans (LIB-03): the file facts of items, missing marks, the pipeline position
/// of each item, and whether a root is offline. Items themselves are written through <c>IMediaItemRepository</c>.
/// </summary>
/// <remarks>
/// Every write method changes only rows that need it and says how many it changed, so that a rescan without changes
/// writes nothing (LIB-03 acceptance).
/// </remarks>
public interface IScanStore
{
    /// <summary>Lists the files of one root.</summary>
    /// <param name="rootId">The root.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Every item of the root that has a path, with what the scan recorded about its file, and every further file of an item
    /// in the root (<c>PartId</c> set), in no particular order.
    /// </returns>
    Task<IReadOnlyList<ScannedFile>> ListFilesAsync(Guid rootId, CancellationToken cancellationToken = default);

    /// <summary>Records the file of an item as seen now, and where the item stands in the pipeline.</summary>
    /// <param name="itemId">The item; it must exist and have a path.</param>
    /// <param name="sizeBytes">The size of the file.</param>
    /// <param name="modifiedAt">The modification time of the file, already cut to microseconds.</param>
    /// <param name="nextStage">The first stage the item needs, or <c>null</c> when the pipeline has nothing for it.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the row is stored. The missing mark and earlier stage failures are cleared.</returns>
    Task SaveFileAsync(Guid itemId, long sizeBytes, DateTimeOffset modifiedAt, ScanPhase? nextStage, CancellationToken cancellationToken = default);

    /// <summary>Marks items as missing, unless they are already.</summary>
    /// <param name="itemIds">The items.</param>
    /// <param name="since">When their files were first not found.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How many items were newly marked.</returns>
    Task<int> MarkMissingAsync(IReadOnlyCollection<Guid> itemIds, DateTimeOffset since, CancellationToken cancellationToken = default);

    /// <summary>Clears the missing mark of items whose files are back.</summary>
    /// <param name="itemIds">The items.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How many marks were cleared.</returns>
    Task<int> ClearMissingAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default);

    /// <summary>Lists the items of a root that have been missing since before a time.</summary>
    /// <param name="rootId">The root.</param>
    /// <param name="before">The end of the grace period: items missing since earlier are due.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The items whose grace period is over.</returns>
    Task<IReadOnlyList<Guid>> ListMissingSinceBeforeAsync(Guid rootId, DateTimeOffset before, CancellationToken cancellationToken = default);

    /// <summary>Finds an item without a file below a parent by what the resolver calls it: the series or season an episode belongs to.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="parentId">The parent, or <c>null</c> at the top of the library.</param>
    /// <param name="kind">The kind of item.</param>
    /// <param name="title">The title, compared exactly.</param>
    /// <param name="year">The year, or <c>null</c> to match an item without one.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The oldest matching item, or <c>null</c>.</returns>
    Task<Guid?> FindContainerAsync(Guid libraryId, Guid? parentId, ItemKind kind, string title, int? year, CancellationToken cancellationToken = default);

    /// <summary>Finds an item with a file below a parent by what the resolver calls it: the film a further file joins (VID-06.3).</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="parentId">The parent, or <c>null</c> at the top of the library.</param>
    /// <param name="kind">The kind of item.</param>
    /// <param name="title">The title, compared exactly.</param>
    /// <param name="year">The year, or <c>null</c> to match an item without one.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The oldest matching item that has a file, or <c>null</c>.</returns>
    Task<Guid?> FindFileItemAsync(Guid libraryId, Guid? parentId, ItemKind kind, string title, int? year, CancellationToken cancellationToken = default);

    /// <summary>Stores a further file of an item.</summary>
    /// <param name="part">The file; the item and the root must exist and the path must not be taken in the root.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the row is stored.</returns>
    Task AddPartAsync(ItemPart part, CancellationToken cancellationToken = default);

    /// <summary>Records a further file as seen now (a changed file); its missing mark is cleared.</summary>
    /// <param name="partId">The row of the file.</param>
    /// <param name="sizeBytes">The size of the file.</param>
    /// <param name="modifiedAt">The modification time of the file, already cut to microseconds.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the row is stored.</returns>
    Task SavePartAsync(Guid partId, long sizeBytes, DateTimeOffset modifiedAt, CancellationToken cancellationToken = default);

    /// <summary>Marks further files as missing, unless they are already.</summary>
    /// <param name="partIds">The rows of the files.</param>
    /// <param name="since">When the files were first not found.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How many files were newly marked.</returns>
    Task<int> MarkPartsMissingAsync(IReadOnlyCollection<Guid> partIds, DateTimeOffset since, CancellationToken cancellationToken = default);

    /// <summary>Clears the missing mark of further files that are back.</summary>
    /// <param name="partIds">The rows of the files.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How many marks were cleared.</returns>
    Task<int> ClearPartsMissingAsync(IReadOnlyCollection<Guid> partIds, CancellationToken cancellationToken = default);

    /// <summary>Lists the further files of a root that have been missing since before a time.</summary>
    /// <param name="rootId">The root.</param>
    /// <param name="before">The end of the grace period: files missing since earlier are due.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The files whose grace period is over.</returns>
    Task<IReadOnlyList<MissingPart>> ListPartsMissingSinceBeforeAsync(Guid rootId, DateTimeOffset before, CancellationToken cancellationToken = default);

    /// <summary>Deletes the row of a further file.</summary>
    /// <param name="partId">The row of the file.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the row existed.</returns>
    Task<bool> DeletePartAsync(Guid partId, CancellationToken cancellationToken = default);

    /// <summary>Makes a further file the main file of its item, because the item's own file is gone.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// <c>true</c> when the item had further files: the best one (one that is not missing first, then the lowest part number,
    /// then the path) moved into the item's path, size, and missing mark, and its row is gone. <c>false</c> when it had none.
    /// </returns>
    Task<bool> PromoteFirstPartAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Deletes the items of a library that have neither a file nor children (a series whose last episode went).</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The deleted items, a season before its series.</returns>
    Task<IReadOnlyList<RemovedContainer>> DeleteEmptyContainersAsync(Guid libraryId, CancellationToken cancellationToken = default);

    /// <summary>Lists the items of a library whose next stage is due.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="now">The current time: an item waiting for a retry is due when its retry time has come.</param>
    /// <param name="maxAttempts">Items whose stage failed this often are left for a full scan.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The due items, oldest first.</returns>
    Task<IReadOnlyList<PendingStage>> ListDueStagesAsync(Guid libraryId, DateTimeOffset now, int maxAttempts, CancellationToken cancellationToken = default);

    /// <summary>Moves an item to its next stage, or records that its stage failed.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="nextStage">The stage the item needs now, or <c>null</c> when it is through.</param>
    /// <param name="attempts">How often <paramref name="nextStage"/> has failed: 0 after a success.</param>
    /// <param name="failure">Why the last attempt failed, or <c>null</c>.</param>
    /// <param name="retryAt">When to try again, or <c>null</c> for at once.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the row is stored.</returns>
    Task SetStageAsync(Guid itemId, ScanPhase? nextStage, int attempts, string? failure, DateTimeOffset? retryAt, CancellationToken cancellationToken = default);

    /// <summary>Gets how often the metadata lookup of an item found nothing (GAPS #101).</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The count; 0 for an item that was matched, never looked up, or has no file.</returns>
    Task<int> GetLookupAttemptsAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Records the outcome of a metadata lookup: nothing found (a retry is due), or matched.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="attempts">How many lookups have found nothing; 0 after a match.</param>
    /// <param name="retryAt">When to look again, or <c>null</c> for no retry (matched, or <see cref="MetadataRetrySchedule.MaxAttempts"/> reached).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the row is stored.</returns>
    Task SetLookupAsync(Guid itemId, int attempts, DateTimeOffset? retryAt, CancellationToken cancellationToken = default);

    /// <summary>Puts the items of a library whose lookup retry is due back at the metadata stage (GAPS #101).</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="now">The current time.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How many items were queued. An item that waits for another stage is left as it is.</returns>
    Task<int> RequeueDueLookupsAsync(Guid libraryId, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>Marks an item as needing the metadata stage now and forgets its lookup count (a manual refresh).</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the item has a file row and was queued; <c>false</c> for an item without a file, such as a series.</returns>
    Task<bool> QueueMetadataAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks many items as needing the metadata stage now and forgets their lookup counts (a refresh of a large tree).
    /// One statement for all of them, so a series of a thousand episodes costs one round trip.
    /// </summary>
    /// <param name="itemIds">The items. Items without a file row are skipped.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How many file rows were queued.</returns>
    Task<int> QueueMetadataManyAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default);

    /// <summary>Lets every failed stage of a library run again (a full scan).</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How many items were reset.</returns>
    Task<int> ResetStageFailuresAsync(Guid libraryId, CancellationToken cancellationToken = default);

    /// <summary>Marks a root offline, unless it already is (D-11: unreachable is never empty).</summary>
    /// <param name="rootId">The root.</param>
    /// <param name="since">When it was found offline.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the root was online until now.</returns>
    Task<bool> MarkRootOfflineAsync(Guid rootId, DateTimeOffset since, CancellationToken cancellationToken = default);

    /// <summary>Marks a root that was offline as reachable again; a root that was online is left alone.</summary>
    /// <param name="rootId">The root.</param>
    /// <param name="seenAt">When it was read.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the root was offline until now.</returns>
    Task<bool> MarkRootOnlineAsync(Guid rootId, DateTimeOffset seenAt, CancellationToken cancellationToken = default);

    /// <summary>Records when the last scan of a whole root finished, so that the scan schedule survives a restart (GAPS #49).</summary>
    /// <param name="rootId">The root.</param>
    /// <param name="scannedAt">When the scan finished.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the time is stored.</returns>
    Task MarkRootScannedAsync(Guid rootId, DateTimeOffset scannedAt, CancellationToken cancellationToken = default);
}
