// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Stratos.MediaEngine.Ffmpeg;
using Stratos.MediaEngine.Running;

namespace Stratos.MediaEngine.Tests.Running;

/// <summary>
/// The FFmpeg installed on the test machine, found the way the server finds it (<c>STRATOS_FFMPEG_PATH</c>, then the
/// <c>PATH</c>). Tests that need it skip with a clear message when there is none.
/// </summary>
internal static class RealFfmpeg
{
    private static readonly Lazy<Task<FfmpegDiscovery>> Discovery = new(() =>
        new FfmpegLocator(new FfmpegOptions(), new ProcessToolRunner(), Environment.GetEnvironmentVariable, File.Exists, AppContext.BaseDirectory)
            .DiscoverAsync(CancellationToken.None));

    /// <summary>Gets the discovery result, skipping the test when FFmpeg is missing.</summary>
    /// <returns>A discovery with a toolchain.</returns>
    public static async Task<FfmpegDiscovery> RequireAsync()
    {
        var discovery = await Discovery.Value;
        Assert.SkipWhen(
            discovery.Toolchain is null,
            $"FFmpeg is not installed (set STRATOS_FFMPEG_PATH or put ffmpeg and ffprobe on the PATH); the real-FFmpeg runner test was skipped. {discovery.Message}");
        return discovery;
    }

    /// <summary>Creates a runner for the real FFmpeg.</summary>
    /// <param name="maxParallelTranscodes">The size of the transcode pool.</param>
    /// <returns>The runner and its limiter, which the caller disposes.</returns>
    public static async Task<(FfmpegRunner Runner, FfmpegLimiter Limiter)> CreateRunnerAsync(int maxParallelTranscodes = 4)
    {
        var discovery = await RequireAsync();
        var options = Options.Create(new FfmpegRunnerOptions { MaxParallelTranscodes = maxParallelTranscodes });
        var limiter = new FfmpegLimiter(options);
        return (new FfmpegRunner(new FixedFfmpegProvider(discovery), limiter, options, NullLogger<FfmpegRunner>.Instance), limiter);
    }
}

/// <summary>An <see cref="IFfmpegProvider"/> with a fixed result.</summary>
/// <param name="discovery">The result to hand out.</param>
internal sealed class FixedFfmpegProvider(FfmpegDiscovery discovery) : IFfmpegProvider
{
    /// <inheritdoc/>
    public Task<FfmpegDiscovery> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(discovery);
}
