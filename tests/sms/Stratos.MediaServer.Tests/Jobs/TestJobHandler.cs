// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using Stratos.Plugin.Abstractions.Jobs;

namespace Stratos.MediaServer.Tests.Jobs;

/// <summary>A job handler whose behavior a test sets, and which records every run.</summary>
/// <param name="kind">The kind it runs.</param>
/// <param name="isAnalysis">Whether its jobs are analysis.</param>
/// <param name="maxAttempts">How many attempts a job gets.</param>
internal sealed class TestJobHandler(string kind, bool isAnalysis = true, int maxAttempts = 3) : IBackgroundJobHandler
{
    /// <inheritdoc/>
    public string Kind => kind;

    /// <inheritdoc/>
    public bool IsAnalysis => isAnalysis;

    /// <inheritdoc/>
    public int MaxAttempts => maxAttempts;

    /// <summary>Gets or sets what a run does; by default it succeeds at once.</summary>
    public Func<BackgroundJobContext, CancellationToken, Task<BackgroundJobResult>> Run { get; set; } =
        (_, _) => Task.FromResult(BackgroundJobResult.Success);

    /// <summary>Gets the runs so far: the job and its attempt.</summary>
    public ConcurrentQueue<(Guid JobId, int Attempt)> Runs { get; } = new();

    /// <inheritdoc/>
    public Task<BackgroundJobResult> RunAsync(BackgroundJobContext context, CancellationToken cancellationToken)
    {
        Runs.Enqueue((context.JobId, context.Attempt));
        return Run(context, cancellationToken);
    }
}
