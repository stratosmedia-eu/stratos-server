// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>
/// The body of <c>GET /api/v1/system/resources</c> (SSM-10.2): how busy the server's machine is. Numbers only, for server
/// admins on the administration port. A value the machine cannot give is omitted, never an error.
/// </summary>
/// <param name="Cpu">Processor use.</param>
/// <param name="Memory">Memory use.</param>
/// <param name="Transcodes">The open streams that re-encode the video, split by what encodes.</param>
/// <param name="Gpus">The graphics cards that could be read; omitted when the server has none it can read.</param>
public sealed record ServerResourcesDto(
    ResourceCpuDto Cpu,
    ResourceMemoryDto Memory,
    ResourceTranscodesDto Transcodes,
    IReadOnlyList<ResourceGpuDto>? Gpus = null);

/// <summary>Processor use of the server machine.</summary>
/// <param name="Cores">The logical processors the server may use.</param>
/// <param name="ProcessPercent">The server process's share of the whole machine in percent (0 to 100), since the last sample.</param>
/// <param name="HostPercent">The whole machine's use in percent (0 to 100), since the last sample; omitted where the system gives no such number.</param>
public sealed record ResourceCpuDto(int Cores, double? ProcessPercent = null, double? HostPercent = null);

/// <summary>Memory use of the server machine.</summary>
/// <param name="ProcessBytes">The working set of the server process.</param>
/// <param name="HostTotalBytes">The machine's memory (or the container limit).</param>
/// <param name="HostUsedBytes">The machine's memory in use.</param>
public sealed record ResourceMemoryDto(long ProcessBytes, long? HostTotalBytes = null, long? HostUsedBytes = null);

/// <summary>The open transcodes split by what does the work.</summary>
/// <param name="Hardware">Transcodes whose video is encoded on a GPU.</param>
/// <param name="Software">Transcodes whose video is encoded on the processor.</param>
public sealed record ResourceTranscodesDto(int Hardware, int Software);

/// <summary>One graphics card.</summary>
/// <param name="Vendor">The vendor key: <c>nvidia</c>, <c>amd</c> or <c>intel</c>.</param>
/// <param name="Name">The card's name when the vendor tool gives one.</param>
/// <param name="LoadPercent">Graphics load in percent.</param>
/// <param name="MemoryUsedBytes">Video memory in use.</param>
/// <param name="MemoryTotalBytes">Video memory in total.</param>
/// <param name="EncoderPercent">Video encoder use in percent.</param>
/// <param name="DecoderPercent">Video decoder use in percent.</param>
public sealed record ResourceGpuDto(
    string Vendor,
    string? Name = null,
    double? LoadPercent = null,
    long? MemoryUsedBytes = null,
    long? MemoryTotalBytes = null,
    double? EncoderPercent = null,
    double? DecoderPercent = null);
