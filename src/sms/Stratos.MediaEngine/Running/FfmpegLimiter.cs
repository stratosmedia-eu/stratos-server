// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.MediaEngine.Commands;

namespace Stratos.MediaEngine.Running;

/// <summary>Limits how many FFmpeg processes run at once, with a separate pool per <see cref="FfmpegJobKind"/>.</summary>
/// <remarks>The limits are read once, at creation: a change in the configuration takes effect after a restart.</remarks>
internal sealed class FfmpegLimiter : IDisposable
{
    private readonly SemaphoreSlim _probes;
    private readonly SemaphoreSlim _transcodes;

    /// <summary>Creates the limiter from the configured limits.</summary>
    /// <param name="options">The limits.</param>
    public FfmpegLimiter(IOptions<FfmpegRunnerOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ProbeLimit = Math.Max(1, options.Value.MaxParallelProbes);
        TranscodeLimit = Math.Max(1, options.Value.MaxParallelTranscodes);
        _probes = new SemaphoreSlim(ProbeLimit, ProbeLimit);
        _transcodes = new SemaphoreSlim(TranscodeLimit, TranscodeLimit);
    }

    /// <summary>Gets the size of the probe pool.</summary>
    public int ProbeLimit { get; }

    /// <summary>Gets the size of the transcode pool.</summary>
    public int TranscodeLimit { get; }

    /// <summary>Gets how many runs of a kind hold a slot now.</summary>
    /// <param name="kind">The pool.</param>
    /// <returns>The slots in use.</returns>
    public int Running(FfmpegJobKind kind) => kind == FfmpegJobKind.Probe
        ? ProbeLimit - _probes.CurrentCount
        : TranscodeLimit - _transcodes.CurrentCount;

    /// <summary>Waits for a slot in the pool of a kind.</summary>
    /// <param name="kind">The pool.</param>
    /// <param name="wait">How long to wait at most; <c>null</c> to wait until <paramref name="cancellationToken"/> is canceled.</param>
    /// <param name="cancellationToken">Token to stop waiting.</param>
    /// <returns>The slot, to dispose when the run ends; <c>null</c> when <paramref name="wait"/> ran out.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<IDisposable?> AcquireAsync(FfmpegJobKind kind, TimeSpan? wait, CancellationToken cancellationToken)
    {
        var pool = kind == FfmpegJobKind.Probe ? _probes : _transcodes;
        var acquired = await pool.WaitAsync(wait ?? Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
        return acquired ? new Slot(pool) : null;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _probes.Dispose();
        _transcodes.Dispose();
    }

    private sealed class Slot(SemaphoreSlim pool) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                pool.Release();
            }
        }
    }
}
