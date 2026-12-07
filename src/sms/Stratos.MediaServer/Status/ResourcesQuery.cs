// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Streaming.Decisions;
using Stratos.MediaServer.Streaming.Hls;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Status;

/// <summary>The read model behind <c>GET /api/v1/system/resources</c> and <c>/system/bandwidth</c> (SSM-10.2): numbers about the machine and its streams.</summary>
/// <param name="host">Processor and memory.</param>
/// <param name="gpu">Graphics cards.</param>
/// <param name="sessions">The open streaming sessions.</param>
/// <param name="meter">The bytes sent.</param>
internal sealed class ResourcesQuery(HostResources host, GpuProbe gpu, HlsSessionManager sessions, BandwidthMeter meter)
{
    /// <summary>Reads processor, memory, graphics cards and the hardware/software split of the open transcodes.</summary>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>The resources; <see cref="ServerResourcesDto.Gpus"/> is omitted when no card could be read.</returns>
    public async Task<ServerResourcesDto> GetAsync(CancellationToken cancellationToken)
    {
        var hardware = 0;
        var software = 0;
        foreach (var session in sessions.Active)
        {
            if (session.Decision.Video is StreamAction.None or StreamAction.Copy)
            {
                continue;
            }

            // Anything that is not the CPU encoder (libx264, libx265, …) runs on a GPU.
            if (session.VideoEncoder.StartsWith("lib", StringComparison.Ordinal))
            {
                software++;
            }
            else
            {
                hardware++;
            }
        }

        var cards = await gpu.ReadAsync(cancellationToken).ConfigureAwait(false);
        return new ServerResourcesDto(host.ReadCpu(), host.ReadMemory(), new ResourceTranscodesDto(hardware, software), cards.Count > 0 ? cards : null);
    }

    /// <summary>Reads what is being sent now.</summary>
    /// <returns>The total rate, the direct-play share and one entry per open streaming session.</returns>
    public ServerBandwidthDto GetBandwidth()
    {
        var streams = new List<StreamBandwidthDto>();
        foreach (var session in sessions.Active)
        {
            var (rate, total) = meter.ForSession(session.Id);
            streams.Add(new StreamBandwidthDto(session.Id, session.ItemId, rate, total));
        }

        var direct = meter.DirectBytesPerSecond();
        return new ServerBandwidthDto(streams.Sum(each => each.BytesPerSecond) + direct, streams, direct);
    }
}
