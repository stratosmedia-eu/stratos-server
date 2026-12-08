// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Scanning;

/// <summary>
/// Runs the stages after discovery and resolving (LIB-03.2): discover → resolve → probe → metadata → images. Each item
/// keeps its place: a stage that fails for one item is retried for that item later, with a doubling wait, and does not
/// stop the others.
/// </summary>
/// <param name="stages">
/// The registered stages, run in the order of <see cref="ScanPhase"/>; several stages of one phase (one per media type,
/// each skipping the libraries it does not serve) run in the order they were registered, and are retried together.
/// </param>
/// <param name="items">Loads the items.</param>
/// <param name="store">Keeps each item's place in the pipeline.</param>
/// <param name="events">Publishes progress.</param>
/// <param name="time">The clock.</param>
/// <param name="options">The retry settings.</param>
public sealed class ScanPipeline(
    IEnumerable<IScanStage> stages,
    IMediaItemRepository items,
    IScanStore store,
    IEventPublisher events,
    TimeProvider time,
    LibraryScanOptions options)
{
    private static readonly ScanPhase[] _phases = [ScanPhase.Probing, ScanPhase.FetchingMetadata, ScanPhase.FetchingImages];

    private readonly IScanStage[] _stages = [.. stages
        .Where(stage => _phases.Contains(stage.Phase))
        .OrderBy(stage => Array.IndexOf(_phases, stage.Phase))];

    /// <summary>Gets the first registered stage, the one a new or changed item starts at; <c>null</c> when none is registered.</summary>
    public ScanPhase? FirstStage => _stages.Length == 0 ? null : _stages[0].Phase;

    /// <summary>Runs every due stage of a library's items.</summary>
    /// <param name="library">The library.</param>
    /// <param name="cancellationToken">Token to cancel the run. An item in the middle of a stage keeps that stage.</param>
    /// <returns>How many stage runs succeeded.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="library"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<int> RunAsync(Library library, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);

        // Items whose lookup found nothing earlier and whose retry time has come go through the metadata stage again (GAPS #101).
        await store.RequeueDueLookupsAsync(library.Id, time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        var due = await store.ListDueStagesAsync(library.Id, time.GetUtcNow(), options.MaxStageAttempts, cancellationToken).ConfigureAwait(false);
        if (due.Count == 0)
        {
            return 0;
        }

        var succeeded = 0;
        foreach (var phaseGroup in due.GroupBy(pending => pending.Stage).OrderBy(group => group.Key))
        {
            var done = 0;
            var total = phaseGroup.Count();
            await events.PublishAsync(new LibraryScanProgressed(library.Id, phaseGroup.Key, 0, total, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
            foreach (var pending in phaseGroup)
            {
                succeeded += await RunItemAsync(library, pending, cancellationToken).ConfigureAwait(false);
                await events.PublishAsync(new LibraryScanProgressed(library.Id, phaseGroup.Key, ++done, total, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
            }
        }

        return succeeded;
    }

    /// <summary>Probes a file whose running time is needed to place a report on a film timeline.</summary>
    /// <param name="library">The visible item's library.</param>
    /// <param name="itemId">The file to probe.</param>
    /// <param name="cancellationToken">Token to cancel the probe.</param>
    /// <returns>Success when the probe stages run, or the failed stage's error.</returns>
    public async Task<Result> ProbeDurationAsync(Library library, Guid itemId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        var item = await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false);
        if (item is null || item.LibraryId != library.Id)
        {
            return MediaItemErrors.NotFound(itemId);
        }

        foreach (var stage in _stages.TakeWhile(stage => stage.Phase == ScanPhase.Probing))
        {
            if (item.DurationMs is not null)
            {
                break;
            }

            var result = await RunStageAsync(stage, library, item, cancellationToken).ConfigureAwait(false);
            if (result.IsFailure)
            {
                return result.Error;
            }

            item = await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false);
            if (item is null)
            {
                return MediaItemErrors.NotFound(itemId);
            }
        }

        return Result.Success();
    }

    /// <summary>Takes one item as far through the pipeline as it gets now.</summary>
    private async Task<int> RunItemAsync(Library library, PendingStage pending, CancellationToken cancellationToken)
    {
        if (await items.GetByIdAsync(pending.ItemId, cancellationToken).ConfigureAwait(false) is not { } item)
        {
            return 0;
        }

        var succeeded = 0;
        var index = IndexFrom(pending.Stage);
        while (index < _stages.Length)
        {
            var stage = _stages[index];
            if (item.Kind == ItemKind.MoviePart && stage.Phase != ScanPhase.Probing)
            {
                break;
            }

            var result = await RunStageAsync(stage, library, item, cancellationToken).ConfigureAwait(false);
            if (result.IsFailure)
            {
                var attempts = (stage.Phase == pending.Stage ? pending.Attempts : 0) + 1;
                var wait = options.StageRetryDelay * Math.Pow(2, Math.Min(attempts - 1, 16));
                await store.SetStageAsync(item.Id, stage.Phase, attempts, result.Error.Message, time.GetUtcNow() + wait, cancellationToken).ConfigureAwait(false);
                return succeeded;
            }

            succeeded++;
            index++;

            // A later stage sees what the earlier one stored (the probe's duration, the metadata's title).
            item = await items.GetByIdAsync(item.Id, cancellationToken).ConfigureAwait(false) ?? item;
        }

        await store.SetStageAsync(item.Id, null, 0, null, null, cancellationToken).ConfigureAwait(false);
        if (item.Kind == ItemKind.MoviePart && pending.Stage == ScanPhase.Probing)
        {
            // The scan's add/update event names the film. Analysis jobs need the probed file's ID.
            await events.PublishAsync(new ItemUpdated(item.Id, library.Id, item.Kind, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        }

        return succeeded;
    }

    /// <summary>The position of the first registered stage at or after a phase (a phase whose stage is gone is skipped).</summary>
    private int IndexFrom(ScanPhase phase)
    {
        var index = Array.FindIndex(_stages, stage => stage.Phase >= phase);
        return index < 0 ? _stages.Length : index;
    }

    /// <summary>
    /// Runs a stage and keeps whatever it throws to its item. Stages are plugin code (probe, metadata providers), so this
    /// is a plugin boundary, the one place a broad catch is allowed (code-style.md "Error Handling").
    /// </summary>
    private static async Task<Result> RunStageAsync(IScanStage stage, Library library, MediaItem item, CancellationToken cancellationToken)
    {
        try
        {
            return await stage.RunAsync(library, item, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return ScanErrors.StageFailed;
        }
    }
}
