// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Jobs;

namespace Stratos.Core.Jobs.Backfill;

/// <summary>
/// Queues the analysis that items already in a library are missing (GAPS #58): trickplay sprites, intro fingerprints, loudness.
/// The add and change events queue it for new items only. The backfill walks the items in batches, skips those that have a
/// result, and stops adding while many jobs of the same kind wait, so a library of thousands never fills the queue at once.
/// </summary>
/// <remarks>
/// An admin asks for a pass over one library (<see cref="Request"/>); a scheduled pass over every library is started by the
/// host while no transcode runs and it is not quiet hours. Passes live in memory: after a restart the scheduled pass looks
/// again, which costs one existence check per item. Jobs go in at low priority and the queue's own rules (TRK-01) hold them.
/// </remarks>
/// <param name="sources">The analyses.</param>
/// <param name="store">Reads items and the queue depth.</param>
/// <param name="queue">The job queue.</param>
/// <param name="options">The backfill options.</param>
/// <param name="time">The clock.</param>
public sealed class AnalysisBackfill(
    IEnumerable<IAnalysisBackfillSource> sources,
    IAnalysisBackfillStore store,
    IBackgroundJobQueue queue,
    AnalysisBackfillOptions options,
    TimeProvider time)
{
    private const int PageSize = 500;

    private readonly Lock _gate = new();
    private readonly List<Pass> _passes = [];
    private readonly IReadOnlyList<IAnalysisBackfillSource> _sources = [.. sources];
    private DateTimeOffset? _scheduledRestUntil;

    /// <summary>Gets the names of the analyses this server can run now.</summary>
    public IReadOnlyList<string> AvailableNames => [.. _sources.Where(source => source.IsAvailable()).Select(source => source.Name)];

    /// <summary>Gets a value indicating whether a pass is still working through its items (a scheduled pass resting between rounds does not count).</summary>
    public bool HasPendingWork
    {
        get
        {
            lock (_gate)
            {
                return _passes.Count > 0;
            }
        }
    }

    /// <summary>Asks for a pass over one library.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="names">The analyses to run; all that are available when empty.</param>
    /// <returns>The names that will run, or a validation error for an unknown name or an analysis that cannot run here.</returns>
    public Result<IReadOnlyList<string>> Request(Guid libraryId, IReadOnlyCollection<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        IReadOnlyList<IAnalysisBackfillSource> chosen;
        if (names.Count == 0)
        {
            chosen = [.. _sources.Where(source => source.IsAvailable())];
        }
        else
        {
            var picked = new List<IAnalysisBackfillSource>();
            foreach (var name in names.Distinct(StringComparer.Ordinal))
            {
                var found = _sources.FirstOrDefault(source => source.Name == name);
                if (found is null)
                {
                    return Result.Failure<IReadOnlyList<string>>(Error.Validation("analysis.kindUnknown", $"Unknown analysis '{name}'. Known: {string.Join(", ", _sources.Select(source => source.Name))}."));
                }

                if (!found.IsAvailable())
                {
                    return Result.Failure<IReadOnlyList<string>>(Error.Conflict("analysis.unavailable", $"The analysis '{name}' cannot run on this server (a tool it needs is missing, or its plugin is off)."));
                }

                picked.Add(found);
            }

            chosen = picked;
        }

        lock (_gate)
        {
            foreach (var source in chosen)
            {
                _passes.RemoveAll(pass => pass.LibraryId == libraryId && pass.Source == source && !pass.Scheduled);
                _passes.Add(new Pass(source, libraryId, scheduled: false));
            }
        }

        return Result.Success<IReadOnlyList<string>>([.. chosen.Select(source => source.Name)]);
    }

    /// <summary>Takes one step: queues a batch for every pass that is due.</summary>
    /// <param name="analysisPaused">Whether analysis waits now (a transcode runs, or quiet hours); the scheduled pass does not start or go on then.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>How many jobs were queued.</returns>
    public async Task<int> StepAsync(bool analysisPaused, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        Pass[] passes;
        lock (_gate)
        {
            if (options.ScheduledEnabled && !analysisPaused && !_passes.Any(pass => pass.Scheduled) && (_scheduledRestUntil is not { } until || now >= until))
            {
                _scheduledRestUntil = null;
                foreach (var source in _sources.Where(source => source.IsAvailable()))
                {
                    _passes.Add(new Pass(source, null, scheduled: true));
                }
            }

            passes = [.. _passes.Where(pass => !(pass.Scheduled && analysisPaused))];
        }

        var queued = 0;
        foreach (var pass in passes)
        {
            queued += await StepPassAsync(pass, cancellationToken).ConfigureAwait(false);
        }

        lock (_gate)
        {
            var hadScheduled = _passes.Any(pass => pass.Scheduled);
            _passes.RemoveAll(pass => pass.Done);
            if (hadScheduled && !_passes.Any(pass => pass.Scheduled))
            {
                _scheduledRestUntil = now + options.Rest;
            }
        }

        return queued;
    }

    private async Task<int> StepPassAsync(Pass pass, CancellationToken cancellationToken)
    {
        var batch = Math.Max(1, options.BatchSize);
        if (!pass.Source.IsAvailable())
        {
            pass.Done = true;
            return 0;
        }

        var waiting = await store.CountOpenJobsAsync(pass.Source.JobKind, cancellationToken).ConfigureAwait(false);
        if (waiting >= Math.Max(1, options.MaxQueued))
        {
            return 0;
        }

        var queued = 0;
        while (queued < batch)
        {
            var ids = await store.ListItemIdsAsync(pass.LibraryId, pass.Source.ItemKinds, pass.Cursor, PageSize, cancellationToken).ConfigureAwait(false);
            var stoppedEarly = false;
            foreach (var id in ids)
            {
                cancellationToken.ThrowIfCancellationRequested();
                pass.Cursor = id;
                if (await pass.Source.HasResultAsync(id, cancellationToken).ConfigureAwait(false))
                {
                    continue;
                }

                await queue.EnqueueAsync(new BackgroundJobRequest(pass.Source.JobKind, id, BackgroundJobPriority.Low), cancellationToken).ConfigureAwait(false);
                if (++queued >= batch)
                {
                    stoppedEarly = true;
                    break;
                }
            }

            if (!stoppedEarly && ids.Count < PageSize)
            {
                pass.Done = true;
                break;
            }
        }

        return queued;
    }

    private sealed class Pass(IAnalysisBackfillSource source, Guid? libraryId, bool scheduled)
    {
        public IAnalysisBackfillSource Source { get; } = source;

        public Guid? LibraryId { get; } = libraryId;

        public bool Scheduled { get; } = scheduled;

        public Guid? Cursor { get; set; }

        public bool Done { get; set; }
    }
}
