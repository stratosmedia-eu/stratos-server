// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Streaming.Decisions;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Jobs;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Streaming;

/// <summary>
/// Asks for a measurement of an item's video bitrate when it is played and the probe stored none (ENG-04): a low-priority
/// background job, once per version of the file. Playback never waits for the measurement.
/// </summary>
/// <param name="store">Tells whether this version of the file was already measured.</param>
/// <param name="queue">The job queue.</param>
public sealed class VideoBitrateRequest(IVideoBitrateStore store, IBackgroundJobQueue queue)
{
    /// <summary>The kind of the job that measures.</summary>
    public const string JobKind = "bitrate.measure";

    /// <summary>
    /// Queues the job when the video stream the playback decision uses has no bitrate and this version of the file has not been
    /// measured yet.
    /// </summary>
    /// <param name="itemId">The item that is being played.</param>
    /// <param name="streams">Its streams.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the job is queued, or at once when there is nothing to measure.</returns>
    public async Task RequestAsync(Guid itemId, IReadOnlyList<MediaStreamDto> streams, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(streams);
        if (PlaybackDecider.PrimaryVideo(streams) is not { Bitrate: null }
            || await store.GetUnmeasuredVersionAsync(itemId, cancellationToken).ConfigureAwait(false) is null)
        {
            return;
        }

        await queue.EnqueueAsync(new BackgroundJobRequest(JobKind, itemId, BackgroundJobPriority.Low), cancellationToken).ConfigureAwait(false);
    }
}
