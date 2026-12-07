// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Ffmpeg;

namespace Stratos.MediaServer.Health;

/// <summary>Runs the FFmpeg discovery when the server starts, so the result is cached and written to the log once.</summary>
/// <param name="ffmpeg">The FFmpeg provider.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class FfmpegStartupService(IFfmpegProvider ffmpeg, ILogger<FfmpegStartupService> logger) : IHostedService
{
    /// <inheritdoc/>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var discovery = await ffmpeg.GetAsync(cancellationToken).ConfigureAwait(false);
        if (discovery.Toolchain is { } toolchain)
        {
            var hwAccels = string.Join(',', toolchain.Capabilities.HwAccels);
            LogFound(discovery.Message, toolchain.Capabilities.Encoders.Count, toolchain.Capabilities.Decoders.Count, hwAccels);
        }
        else
        {
            LogMissing(discovery.Message);
        }
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "{Message} {Encoders} encoders, {Decoders} decoders, hardware acceleration: [{HwAccels}].")]
    private partial void LogFound(string message, int encoders, int decoders, string hwAccels);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Message}")]
    private partial void LogMissing(string message);
}
