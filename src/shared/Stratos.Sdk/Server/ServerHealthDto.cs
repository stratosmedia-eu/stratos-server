// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Server;

/// <summary>How well one part of the server is doing (OPS-02).</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<HealthState>))]
public enum HealthState
{
    /// <summary>The part works.</summary>
    Healthy,

    /// <summary>The part works with a limit, for example FFmpeg is missing or a disk is nearly full.</summary>
    Degraded,

    /// <summary>The part does not work.</summary>
    Unhealthy,

    /// <summary>The part is not set up, so nothing is checked and nothing is contacted.</summary>
    NotConfigured,
}

/// <summary>One part of the health dashboard.</summary>
/// <param name="Key">The part: <c>database</c>, <c>migrations</c>, <c>ffmpeg</c>, <c>icu</c>, <c>storage</c>, <c>jobs</c>, or <c>relay</c>. A client shows a part it does not know by its key.</param>
/// <param name="State">How the part is doing.</param>
public sealed record HealthCheckItemDto(string Key, HealthState State);

/// <summary>
/// The body of <c>GET /api/v1/system/health</c> (OPS-02, D-25): what a server admin needs to see whether the server is well.
/// Numbers and states only, no names, paths or messages; nothing in it leaves the server unless the admin exports the bundle.
/// </summary>
/// <param name="Checks">The parts, worst first is not promised; the client orders them.</param>
/// <param name="RunningJobs">Background jobs running now.</param>
/// <param name="QueuedJobs">Background jobs waiting.</param>
/// <param name="FailedJobs">Background jobs that failed and are still listed.</param>
/// <param name="DataFreeBytes">Available bytes on the data directory's volume; omitted when it cannot be read.</param>
/// <param name="CacheFreeBytes">Available bytes on the cache directory's volume; omitted when it cannot be read.</param>
public sealed record ServerHealthDto(
    IReadOnlyList<HealthCheckItemDto> Checks,
    int RunningJobs,
    int QueuedJobs,
    int FailedJobs,
    long? DataFreeBytes = null,
    long? CacheFreeBytes = null);
