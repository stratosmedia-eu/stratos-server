// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Ffmpeg;
using Stratos.Core.Results;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Running;

namespace Stratos.MediaEngine.Probing;

/// <summary>The probe: builds the ffprobe command, runs it through <see cref="IFfmpegRunner"/>, and parses the JSON.</summary>
/// <param name="runner">The only way the server starts ffprobe.</param>
public sealed class MediaProber(IFfmpegRunner runner) : IMediaProber
{
    /// <inheritdoc/>
    public async Task<Result<MediaInfo>> ProbeAsync(MediaInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var command = new FfprobeCommandBuilder(input).ShowFormat().ShowStreams().ShowChapters().Build();
        var run = await runner.RunAsync(command, null, cancellationToken).ConfigureAwait(false);
        if (run.IsFailure)
        {
            return run.Error;
        }

        // A cut-off document is not JSON, so it fails to parse and is not mistaken for a short file.
        return run.Value.StandardOutputTruncated ? FfmpegErrors.Failed(0) : FfprobeParser.Parse(run.Value.StandardOutput);
    }
}
