// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.MediaServer.Status;

namespace Stratos.MediaServer.Streaming.Hls;

/// <summary>
/// Stops HLS sessions nobody asks for any more (STR-03.6), and at start deletes the session directories an earlier run
/// of the server left in the cache.
/// </summary>
/// <param name="sessions">The sessions.</param>
/// <param name="options">The idle timeout.</param>
/// <param name="meter">The bandwidth counters, whose entries of ended sessions are removed here.</param>
internal sealed class HlsSessionReaper(HlsSessionManager sessions, IOptions<HlsOptions> options, BandwidthMeter meter) : BackgroundService
{
    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        sessions.DeleteOrphans();

        // Half the timeout, between 1 and 30 seconds: a session lives at most one and a half timeouts after its last request.
        var interval = TimeSpan.FromSeconds(Math.Clamp(options.Value.IdleTimeoutSeconds / 2.0, 1, 30));
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(interval, stoppingToken).ConfigureAwait(false);
                await sessions.ReapIdleAsync(stoppingToken).ConfigureAwait(false);
                meter.Retain(sessions.Active.Select(each => each.Id).ToHashSet());
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The server stops; the manager stops the sessions when it is disposed.
        }
    }
}
