// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Access;
using Stratos.Core.Events;
using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.Sdk;
using Stratos.Core.Results;
using Stratos.Sdk.Progress;

namespace Stratos.Core.Playback;

/// <summary>
/// Takes the progress a client reports and keeps the profile's playback state (PROG-01): the position to resume from and
/// whether the item is played. The REST endpoint, the hub, and the Jellyfin-compatible routes all end here.
/// </summary>
/// <param name="access">The visibility filter (D-13): an item the profile may not see is "not found".</param>
/// <param name="items">Reads the item, for its duration.</param>
/// <param name="states">Stores the state.</param>
/// <param name="gate">Limits the database writes.</param>
/// <param name="activity">Counts plays and watch time for the admin Dashboard.</param>
/// <param name="events">Tells the profile's other devices.</param>
/// <param name="options">The played and resume thresholds.</param>
/// <param name="time">The clock.</param>
/// <param name="browse">Reads the visible film and its playable files.</param>
/// <remarks>
/// <para>
/// <b>Rules.</b> At or beyond <see cref="ProgressOptions.PlayedAfterPercent"/> of the duration the item is played and its
/// position is reset to 0. Below <see cref="ProgressOptions.MinResumeMs"/> it counts as not started: position 0 (an item
/// that was played stays played). In between it is in progress, and an item that was played is not played any more.
/// An item with no known duration is never played by progress, only by the profile saying so.
/// </para>
/// <para>Only an item with a file can have progress; a series or a season cannot.</para>
/// </remarks>
public sealed class ReportProgressHandler(
    IContentAccessPolicy access,
    IMediaItemRepository items,
    IPlaybackStateRepository states,
    ProgressWriteGate gate,
    PlayActivityRecorder activity,
    IEventPublisher events,
    ProgressOptions options,
    TimeProvider time,
    IItemBrowseQueries browse)
{
    /// <summary>Handles one report.</summary>
    /// <param name="profileId">The profile that is playing.</param>
    /// <param name="report">The item, the position, and whether playback is paused.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success, or <see cref="PlaybackStateErrors.PositionInvalid"/>, or <see cref="MediaItemErrors.NotFound(Guid)"/> when the
    /// item does not exist, has no file, or the profile may not see it.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="report"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid profileId, ProgressReport report, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (report.PositionMs < 0)
        {
            return PlaybackStateErrors.PositionInvalid;
        }

        var item = await FindPlayableAsync(profileId, report.ItemId, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return MediaItemErrors.NotFound(report.ItemId);
        }

        var timeline = (item.Kind == ItemKind.Movie || item.Kind == ItemKind.MoviePart)
            && await browse.GetAsync(item.Id, profileId, cancellationToken).ConfigureAwait(false) is { } visible
            ? await MovieTimeline.LoadAsync(browse, visible, profileId, cancellationToken).ConfigureAwait(false)
            : null;
        var ownerId = item.Id;
        var positionMs = report.PositionMs;
        var durationMs = item.DurationMs;
        if (item.Kind == ItemKind.MoviePart)
        {
            // A file-relative report cannot be placed until the earlier files have been probed.
            if (timeline?.OffsetOf(item.Id) is not { } offset || positionMs > long.MaxValue - offset)
            {
                return PlaybackStateErrors.PositionInvalid;
            }

            ownerId = timeline.FilmId;
            positionMs += offset;
        }

        if (timeline is not null)
        {
            durationMs = timeline.DurationMs;
        }

        var now = time.GetUtcNow();
        var played = durationMs is > 0 and var duration && (decimal)positionMs * 100 >= (decimal)duration * options.EffectivePlayedAfterPercent;
        var resumable = !played && positionMs >= options.MinResumeMs;

        // Writing less than the report says is the point (PROG-01.4); what ends or pauses playback is never dropped.
        if (gate.TryWrite(profileId, ownerId, mustWrite: played || report.IsPaused))
        {
            if (played)
            {
                await states.CompleteAsync(profileId, ownerId, now, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                var current = await states.GetAsync(profileId, ownerId, cancellationToken).ConfigureAwait(false);
                var next = PlaybackState.Create(profileId, ownerId, resumable ? positionMs : 0, !resumable && current?.IsPlayed == true, now).Value;
                await states.SaveAsync(next, cancellationToken).ConfigureAwait(false);
            }
        }

        await activity.RecordAsync(profileId, ownerId, positionMs, report.IsPaused, cancellationToken).ConfigureAwait(false);
        await events.PublishAsync(new ProgressReported(profileId, ownerId, positionMs, report.IsPaused, now), cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    private async Task<MediaItem?> FindPlayableAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken)
    {
        if (!await access.CanSeeItemAsync(profileId, itemId, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is { Path: not null } item ? item : null;
    }
}
