// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Hls;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Transcoding;

/// <summary>Chooses the GPU an HLS run encodes on from the capability probe's matrix; <c>null</c> means libx264 on the CPU.</summary>
internal static class HlsHardwareSelector
{
    /// <summary>Picks a backend whose H.264 encode passed its probe: VA-API first, then Quick Sync.</summary>
    /// <param name="capabilities">The probe's matrix.</param>
    /// <param name="renderNode">The render node to open, or <c>null</c> to let FFmpeg choose.</param>
    /// <param name="sourceCodec">The source video's codec (<c>hevc</c>, <c>h264</c>), or <c>null</c> when unknown.</param>
    /// <param name="sourceBitDepth">The source video's bit depth, or <c>null</c> when unknown (taken as 8).</param>
    /// <returns>The GPU to use, or <c>null</c> for the software encoder.</returns>
    public static HlsHardware? Select(TranscodingCapabilitiesDto capabilities, string? renderNode, string? sourceCodec, int? sourceBitDepth)
    {
        ArgumentNullException.ThrowIfNull(capabilities);
        foreach (var (name, backend) in new[] { ("vaapi", HlsHardwareBackend.Vaapi), ("qsv", HlsHardwareBackend.Qsv) })
        {
            var found = capabilities.Backends.FirstOrDefault(each => string.Equals(each.Name, name, StringComparison.Ordinal));
            if (found is null || !found.Encode.Contains("h264", StringComparer.Ordinal))
            {
                continue;
            }

            var decode = backend == HlsHardwareBackend.Vaapi && CanDecode(found, sourceCodec, sourceBitDepth);
            return new HlsHardware(backend, renderNode, decode);
        }

        return null;
    }

    /// <summary>Finds the first render node of the machine.</summary>
    /// <returns>For example <c>/dev/dri/renderD128</c>, or <c>null</c> when there is none.</returns>
    public static string? FindRenderNode()
    {
        try
        {
            return Directory.Exists("/dev/dri")
                ? Directory.EnumerateFiles("/dev/dri", "renderD*").Order(StringComparer.Ordinal).FirstOrDefault()
                : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool CanDecode(TranscodingBackendDto backend, string? codec, int? bitDepth)
    {
        var name = (codec?.ToLowerInvariant(), bitDepth is > 8) switch
        {
            ("hevc" or "h265", true) => "hevc10",
            ("hevc" or "h265", false) => "hevc",
            ("h264" or "avc", false) => "h264",
            ("av1", false) => "av1",
            _ => null,
        };
        return name is not null && backend.Decode.Contains(name, StringComparer.Ordinal);
    }
}
