// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.
using Stratos.Sdk.Jobs;
using Stratos.Sdk.Playback;

namespace Stratos.Sdk.Server;

/// <summary>The body of <c>GET /api/v1/system/status</c> (ADM-04, D-30): what the server is doing now.</summary>
/// <param name="Counts">Numbers only; no names or titles. Every caller who may see the status gets them.</param>
/// <param name="Details">Who watches what and which jobs run; only for a server admin, omitted otherwise.</param>
public sealed record ServerStatusDto(StatusCountsDto Counts, ServerStatusDetailsDto? Details = null);

/// <summary>The counts of the status read model (D-30: the only part the home network sees without signing in).</summary>
/// <param name="ActiveStreams">Open streaming sessions (a remux or a transcode).</param>
/// <param name="Transcodes">Of those, the ones that re-encode the video.</param>
/// <param name="RunningJobs">Background jobs running now.</param>
/// <param name="QueuedJobs">Background jobs waiting.</param>
/// <param name="FailedJobs">Background jobs that failed and are still listed.</param>
/// <param name="OutsideServicesOn">Outside services the admin switched on.</param>
public sealed record StatusCountsDto(int ActiveStreams, int Transcodes, int RunningJobs, int QueuedJobs, int FailedJobs, int OutsideServicesOn);

/// <summary>The part of the status that names things: for server admins.</summary>
/// <param name="Version">The server version.</param>
/// <param name="UptimeMs">Milliseconds since the server started.</param>
/// <param name="Streams">The open streaming sessions.</param>
/// <param name="Jobs">The running and queued background jobs.</param>
/// <param name="OutsideServices">The keys of the outside services that are on.</param>
/// <param name="DataFreeBytes">Available bytes on the data directory's volume.</param>
/// <param name="CacheFreeBytes">Available bytes on the cache directory's volume.</param>
public sealed record ServerStatusDetailsDto(
    string Version,
    long UptimeMs,
    IReadOnlyList<StatusStreamDto> Streams,
    IReadOnlyList<StatusJobDto> Jobs,
    IReadOnlyList<string> OutsideServices,
    long? DataFreeBytes = null,
    long? CacheFreeBytes = null);

/// <summary>One open streaming session.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Method">Direct stream or transcode.</param>
/// <param name="Reasons">Why direct play was not chosen (playback reason codes).</param>
/// <param name="Title">The item's title, when it could be read.</param>
/// <param name="ProfileName">The name of the profile that watches.</param>
public sealed record StatusStreamDto(Guid ItemId, PlayMethod Method, IReadOnlyList<string> Reasons, string? Title = null, string? ProfileName = null);

/// <summary>One background job in the status.</summary>
/// <param name="Kind">The job kind.</param>
/// <param name="State">Queued or running.</param>
public sealed record StatusJobDto(string Kind, BackgroundJobState State);
