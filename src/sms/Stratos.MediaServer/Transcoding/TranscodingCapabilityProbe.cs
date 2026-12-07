// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Ffmpeg;
using Stratos.MediaEngine.Hls;
using Stratos.MediaEngine.Running;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Transcoding;

/// <summary>Probes FFmpeg's advertised backends with short test encodes and keeps the latest matrix in memory.</summary>
/// <param name="ffmpeg">The discovered FFmpeg toolchain and its encoder/decoder listings.</param>
/// <param name="runner">Runs the short probe commands.</param>
/// <param name="time">The probe clock.</param>
/// <param name="logger">Logs probe outcomes.</param>
/// <param name="renderNode">Finds the GPU's render node (<c>/dev/dri/renderD128</c>); <c>null</c> lets FFmpeg choose. Defaults to the machine's first.</param>
internal sealed partial class TranscodingCapabilityProbe(IFfmpegProvider ffmpeg, IFfmpegRunner runner, TimeProvider time, ILogger<TranscodingCapabilityProbe> logger, Func<string?>? renderNode = null)
{
    private readonly Func<string?> _renderNode = renderNode ?? HlsHardwareSelector.FindRenderNode;

    private static readonly TranscodingBackendDto _software = new("software", [], []);
    private static readonly CodecProbe[] _codecs =
    [
        new("h264", "h264", "libx264", "h264", "h264_cuvid"),
        new("hevc", "hevc", "libx265", "hevc", "hevc_cuvid"),
        new("hevc10", "hevc", "libx265", "hevc", "hevc_cuvid", "main10"),
        new("av1", "av1", "libsvtav1", "av1", "av1_cuvid"),
    ];

    private static readonly FfmpegRunOptions _hardwareProbeOptions = new() { FailureLogLevel = LogLevel.Debug };

    private static readonly BackendProbe[] _backends =
    [
        new("vaapi", "vaapi", ["h264_vaapi", "hevc_vaapi", "hevc_vaapi", "av1_vaapi"], "vaapi", true, "vaapi"),
        new("qsv", "qsv", ["h264_qsv", "hevc_qsv", "hevc_qsv", "av1_qsv"], "qsv", true, "qsv"),
        new("nvenc", "cuda", ["h264_nvenc", "hevc_nvenc", "hevc_nvenc", "av1_nvenc"], "cuvid", false),
        new("amf", "d3d11va", ["h264_amf", "hevc_amf", "hevc_amf", "av1_amf"], "d3d11va", false),
        new("videotoolbox", "videotoolbox", ["h264_videotoolbox", "hevc_videotoolbox", "hevc_videotoolbox", "av1_videotoolbox"], "videotoolbox", false),
    ];

    private TranscodingCapabilitiesDto _current = new([_software]);

    /// <summary>Gets the cached matrix. Software is present before the first probe and when FFmpeg is unavailable.</summary>
    public TranscodingCapabilitiesDto Get() => Volatile.Read(ref _current);

    /// <summary>Runs a fresh capability probe and atomically replaces the cached matrix.</summary>
    /// <param name="cancellationToken">Stops waiting for the probe.</param>
    public async Task ProbeAsync(CancellationToken cancellationToken)
    {
        var discovery = await ffmpeg.GetAsync(cancellationToken).ConfigureAwait(false);
        if (discovery.Toolchain is not { } toolchain)
        {
            Volatile.Write(ref _current, new TranscodingCapabilitiesDto([_software], ProbedAt: time.GetUtcNow()));
            if (logger.IsEnabled(LogLevel.Information))
            {
                LogBackendsFound(logger, _software.Name);
            }

            return;
        }

        var capabilities = toolchain.Capabilities;
        var backends = new List<TranscodingBackendDto> { SoftwareBackend(capabilities) };
        var decodeSources = await CreateDecodeSourcesAsync(capabilities, cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var backend in _backends)
            {
                var advertised = _codecs.Select((codec, index) => (codec, index))
                    .Where(each => capabilities.CanEncode(backend.Encoders[each.index]))
                    .ToArray();
                if (advertised.Length == 0 && !capabilities.HwAccels.Contains(backend.HwAccel, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                var encoded = new List<string>();
                foreach (var (codec, index) in advertised)
                {
                    if (await TestEncodeAsync(backend, backend.Encoders[index], codec.Profile, cancellationToken).ConfigureAwait(false))
                    {
                        encoded.Add(codec.Name);
                    }
                }

                var decoded = new List<string>();
                if (capabilities.HwAccels.Contains(backend.HwAccel, StringComparer.OrdinalIgnoreCase))
                {
                    foreach (var codec in _codecs)
                    {
                        if (!decodeSources.TryGetValue(codec.Name, out var source))
                        {
                            continue;
                        }

                        var decoder = capabilities.CanDecode(codec.HardwareDecoder(backend.DecoderSuffix))
                            ? codec.HardwareDecoder(backend.DecoderSuffix)
                            : codec.Decoder;
                        if (capabilities.CanDecode(decoder) && await TestDecodeAsync(backend, decoder, source, cancellationToken).ConfigureAwait(false))
                        {
                            decoded.Add(codec.Name);
                        }
                    }
                }

                if (encoded.Count > 0 || decoded.Count > 0)
                {
                    backends.Add(new TranscodingBackendDto(backend.Name, decoded.Distinct(StringComparer.Ordinal).ToArray(), encoded.Distinct(StringComparer.Ordinal).ToArray()));
                }
            }
        }
        finally
        {
            foreach (var path in decodeSources.Values.Distinct(StringComparer.Ordinal))
            {
                TryDelete(path);
            }
        }

        Volatile.Write(ref _current, new TranscodingCapabilitiesDto(backends, toolchain.FfmpegPath, toolchain.Version, time.GetUtcNow()));
        if (logger.IsEnabled(LogLevel.Information))
        {
            var backendNames = string.Join(", ", backends.Select(backend => backend.Name));
            LogBackendsFound(logger, backendNames);
        }
    }

    private async Task<bool> TestEncodeAsync(BackendProbe backend, string encoder, string? profile, CancellationToken cancellationToken)
    {
        var devices = InitDevices(backend);
        var command = new FfmpegCommandBuilder(FfmpegJobKind.Probe)
            .GeneratedInput(FilterGraph.Of(new Filter("testsrc").With("size", "64x64").With("rate", "1").With("duration", "1")))
            .Output(MediaOutput.Discard, output =>
            {
                output.NoAudio().VideoCodec(new FfmpegCodec(encoder)).VideoBitrate(500_000).DurationMs(1_000);
                if (profile is not null)
                {
                    output.Option("-profile:v", profile);
                }

                foreach (var device in devices)
                {
                    output.Option("-init_hw_device", device);
                }

                if (backend.InitDeviceType is not null)
                {
                    output.Option("-filter_hw_device", HlsHardware.DeviceName);
                }

                if (backend.NeedsUploadFilter)
                {
                    var pixelFormat = profile == "main10" ? "p010le" : "nv12";

                    // QSV's frame pool has a fixed size; without extra frames the upload fails with "requires a fixed frame pool size".
                    var upload = backend.Name == "qsv" ? new Filter("hwupload").With("extra_hw_frames", 64) : new Filter("hwupload");
                    output.VideoFilter(FilterGraph.Of(new Filter("format").With("pix_fmts", pixelFormat), upload));
                }
            })
            .Build();
        return (await runner.RunAsync(command, _hardwareProbeOptions, cancellationToken).ConfigureAwait(false)).IsSuccess;
    }

    private async Task<IReadOnlyDictionary<string, string>> CreateDecodeSourcesAsync(FfmpegCapabilities capabilities, CancellationToken cancellationToken)
    {
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var codec in _codecs)
        {
            if (!capabilities.CanEncode(codec.SoftwareEncoder))
            {
                continue;
            }

            var path = Path.Combine(Path.GetTempPath(), $"stratos-transcoding-probe-{Guid.NewGuid():N}.mkv");
            var command = new FfmpegCommandBuilder(FfmpegJobKind.Probe)
                .GeneratedInput(FilterGraph.Of(new Filter("testsrc").With("size", "64x64").With("rate", "1").With("duration", "1")))
                .Output(MediaOutput.ToFile(path), output =>
                {
                    output.NoAudio().VideoCodec(new FfmpegCodec(codec.SoftwareEncoder)).DurationMs(1_000).Format("matroska");
                    if (codec.Profile is not null)
                    {
                        output.Option("-profile:v", codec.Profile);
                        output.Option("-pix_fmt", "yuv420p10le");
                    }
                    else
                    {
                        output.Option("-pix_fmt", "yuv420p");
                    }
                })
                .Build();
            var keep = false;
            try
            {
                keep = (await runner.RunAsync(command, cancellationToken: cancellationToken).ConfigureAwait(false)).IsSuccess && File.Exists(path);
                if (keep)
                {
                    sources[codec.Name] = path;
                }
            }
            finally
            {
                if (!keep)
                {
                    TryDelete(path);
                }
            }
        }

        return sources;
    }

    private async Task<bool> TestDecodeAsync(BackendProbe backend, string decoder, string inputPath, CancellationToken cancellationToken)
    {
        var devices = InitDevices(backend);
        var command = new FfmpegCommandBuilder(FfmpegJobKind.Probe)
            .Input(MediaInput.FromFile(inputPath), input =>
            {
                // The device is opened by name, so the decoder never has to guess which GPU or render node to use.
                foreach (var device in devices)
                {
                    input.Option("-init_hw_device", device);
                }

                if (decoder.EndsWith("_qsv", StringComparison.Ordinal))
                {
                    // The QSV decoder is its own codec; "-hwaccel qsv" on top leaves the frames on the GPU, which rawvideo cannot take.
                    input.Option("-c:v", decoder);
                    return;
                }

                input.Option("-hwaccel", backend.HwAccel);
                if (devices.Count > 0)
                {
                    input.Option("-hwaccel_device", HlsHardware.DeviceName);
                }

                if (decoder.EndsWith("_cuvid", StringComparison.Ordinal))
                {
                    input.Option("-c:v", decoder);
                }
            })
            .Output(MediaOutput.Discard, output => output.NoAudio().VideoCodec(new FfmpegCodec("rawvideo")).DurationMs(1_000))
            .Build();
        return (await runner.RunAsync(command, _hardwareProbeOptions, cancellationToken).ConfigureAwait(false)).IsSuccess;
    }

    private List<string> InitDevices(BackendProbe backend) => backend.InitDeviceType switch
    {
        "vaapi" => [.. new HlsHardware(HlsHardwareBackend.Vaapi, _renderNode(), false).InitDevices],
        "qsv" => [.. new HlsHardware(HlsHardwareBackend.Qsv, _renderNode(), false).InitDevices],
        _ => [],
    };

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Probe clips are temporary and the system cleans its temp folder.
        }
    }

    private static TranscodingBackendDto SoftwareBackend(FfmpegCapabilities capabilities)
    {
        var decode = _codecs.Where(codec => capabilities.CanDecode(codec.Decoder)).Select(codec => codec.Name).Distinct(StringComparer.Ordinal).ToArray();
        var encode = _codecs.Where(codec => capabilities.CanEncode(codec.SoftwareEncoder)).Select(codec => codec.Name).Distinct(StringComparer.Ordinal).ToArray();
        return new TranscodingBackendDto("software", decode, encode);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Transcoding backends found: {Backends}.")]
    private static partial void LogBackendsFound(ILogger logger, string backends);

    private sealed record CodecProbe(string Name, string Decoder, string SoftwareEncoder, string BaseHardwareDecoder, string NvidiaDecoder, string? Profile = null)
    {
        public string HardwareDecoder(string suffix) => suffix switch
        {
            "cuvid" => NvidiaDecoder,
            "qsv" => BaseHardwareDecoder + "_qsv",
            _ => Decoder,
        };
    }

    private sealed record BackendProbe(string Name, string HwAccel, string[] Encoders, string DecoderSuffix, bool NeedsUploadFilter, string? InitDeviceType = null);
}
