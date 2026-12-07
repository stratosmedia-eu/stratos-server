// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Hls;

/// <summary>The GPU interfaces an HLS run can encode H.264 with.</summary>
public enum HlsHardwareBackend
{
    /// <summary>VA-API (Intel and AMD on Linux): <c>h264_vaapi</c>.</summary>
    Vaapi,

    /// <summary>Intel Quick Sync: <c>h264_qsv</c>.</summary>
    Qsv,
}

/// <summary>The GPU an HLS run encodes on, as the capability probe found it working.</summary>
/// <param name="Backend">The interface.</param>
/// <param name="DevicePath">The render node (<c>/dev/dri/renderD128</c>), or <c>null</c> to let FFmpeg choose (Windows).</param>
/// <param name="Decode">Whether the source's codec decodes on the GPU too (VA-API only; QSV decodes on the CPU in HLS runs).</param>
public sealed record HlsHardware(HlsHardwareBackend Backend, string? DevicePath, bool Decode)
{
    /// <summary>The name FFmpeg's <c>-init_hw_device</c> gives the device in every command.</summary>
    public const string DeviceName = "hw";

    /// <summary>Gets FFmpeg's encoder name.</summary>
    public string Encoder => Backend == HlsHardwareBackend.Vaapi ? "h264_vaapi" : "h264_qsv";

    /// <summary>Gets FFmpeg's <c>-hwaccel</c> name.</summary>
    public string HwAccel => Backend == HlsHardwareBackend.Vaapi ? "vaapi" : "qsv";

    /// <summary>Gets the values of the <c>-init_hw_device</c> options. QSV is derived from VA-API on a render node, which gives it the device and a frame pool that works on Linux.</summary>
    public IReadOnlyList<string> InitDevices => (Backend, DevicePath) switch
    {
        (HlsHardwareBackend.Vaapi, { } path) => [$"vaapi={DeviceName}:{path}"],
        (HlsHardwareBackend.Qsv, { } path) => [$"vaapi=va:{path}", $"qsv={DeviceName}@va"],
        (HlsHardwareBackend.Vaapi, null) => ["vaapi=" + DeviceName],
        _ => ["qsv=" + DeviceName],
    };
}
