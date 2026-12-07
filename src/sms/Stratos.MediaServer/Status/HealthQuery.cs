// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Status;

/// <summary>
/// The health read model (OPS-02): the readiness checks (database, migrations, FFmpeg, ICU) plus storage and jobs from the
/// status read model (<see cref="StatusQuery"/>), so there is one source for each number. It reads this server only and contacts
/// nothing; the relay row is <see cref="HealthState.NotConfigured"/> until a relay is set up.
/// </summary>
/// <param name="checks">Runs the registered readiness checks.</param>
/// <param name="status">The status read model: jobs and free space.</param>
internal sealed class HealthQuery(HealthCheckService checks, StatusQuery status)
{
    /// <summary>Free space below which the storage part is degraded (1 GiB).</summary>
    public const long LowFreeBytes = 1L << 30;

    /// <summary>Free space below which the storage part is unhealthy (100 MiB).</summary>
    public const long CriticalFreeBytes = 100L << 20;

    /// <summary>Reads the health.</summary>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>The parts with their states, and the numbers behind storage and jobs.</returns>
    public async Task<ServerHealthDto> GetAsync(CancellationToken cancellationToken)
    {
        var report = await checks.CheckHealthAsync(cancellationToken).ConfigureAwait(false);
        var detailed = (await status.GetAsync(includeDetails: true, includeNames: false, cancellationToken).ConfigureAwait(false)).Details;
        var counts = (await status.GetAsync(includeDetails: false, includeNames: false, cancellationToken).ConfigureAwait(false)).Counts;

        var items = report.Entries
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => new HealthCheckItemDto(entry.Key, ToState(entry.Value.Status)))
            .ToList();
        items.Add(new HealthCheckItemDto("storage", StorageState(detailed?.DataFreeBytes, detailed?.CacheFreeBytes)));
        items.Add(new HealthCheckItemDto("jobs", counts.FailedJobs > 0 ? HealthState.Degraded : HealthState.Healthy));
        items.Add(new HealthCheckItemDto("relay", HealthState.NotConfigured));
        return new ServerHealthDto(items, counts.RunningJobs, counts.QueuedJobs, counts.FailedJobs, detailed?.DataFreeBytes, detailed?.CacheFreeBytes);
    }

    /// <summary>Judges the free space of the two volumes: the lower of the two counts; unreadable is degraded.</summary>
    /// <param name="dataFree">Free bytes of the data volume, or <see langword="null"/>.</param>
    /// <param name="cacheFree">Free bytes of the cache volume, or <see langword="null"/>.</param>
    /// <returns>The state.</returns>
    internal static HealthState StorageState(long? dataFree, long? cacheFree)
    {
        if (dataFree is null && cacheFree is null)
        {
            return HealthState.Degraded;
        }

        var lowest = Math.Min(dataFree ?? long.MaxValue, cacheFree ?? long.MaxValue);
        return lowest < CriticalFreeBytes ? HealthState.Unhealthy : lowest < LowFreeBytes ? HealthState.Degraded : HealthState.Healthy;
    }

    private static HealthState ToState(HealthStatus status) => status switch
    {
        HealthStatus.Healthy => HealthState.Healthy,
        HealthStatus.Degraded => HealthState.Degraded,
        _ => HealthState.Unhealthy,
    };
}
