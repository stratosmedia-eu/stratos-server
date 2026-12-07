// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Jobs;

/// <summary>Wakes the runner when there may be work: a job was enqueued or one ended.</summary>
public sealed class BackgroundJobSignal : IDisposable
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    /// <summary>Wakes the runner (several calls before it wakes count once).</summary>
    public void Set()
    {
        try
        {
            _signal.Release();
        }
        catch (SemaphoreFullException)
        {
            // Already set: the runner wakes once for all of them.
        }
    }

    /// <summary>Waits until the signal is set or the time is up.</summary>
    /// <param name="timeout">How long to wait at most.</param>
    /// <param name="cancellationToken">Token to stop waiting.</param>
    /// <returns>A task that completes when the runner should look for work.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => _signal.WaitAsync(timeout, cancellationToken);

    /// <inheritdoc/>
    public void Dispose() => _signal.Dispose();
}
