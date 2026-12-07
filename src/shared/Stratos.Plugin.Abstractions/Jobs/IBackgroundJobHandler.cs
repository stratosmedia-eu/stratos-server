// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Extensions;
using Stratos.Sdk.Jobs;

namespace Stratos.Plugin.Abstractions.Jobs;

/// <summary>
/// Runs the jobs of one kind (TRK-01). A plugin registers one per kind in <see cref="IStratosPlugin.ConfigureServices"/>
/// (<c>services.AddScoped&lt;IBackgroundJobHandler, TrickplayJobHandler&gt;()</c>); each job runs in its own scope.
/// </summary>
/// <remarks>
/// <para>
/// A handler must stop soon when its token is canceled: the server cancels a job when it shuts down, and pauses
/// <see cref="IsAnalysis"/> jobs while a transcode runs or during quiet hours. A canceled job goes back to the queue and
/// starts again from the beginning later, without using up an attempt; work worth keeping is saved by the handler itself.
/// </para>
/// <para>
/// An exception counts as <see cref="BackgroundJobResult.RetryLater"/>. A job that runs FFmpeg runs it through the
/// server's FFmpeg runner, whose own limits on parallel processes apply on top of <see cref="MaxConcurrency"/>.
/// </para>
/// </remarks>
public interface IBackgroundJobHandler : IExtension
{
    /// <summary>Gets the kind of job this handler runs (<see cref="BackgroundJobRequest.Kind"/>). One handler per kind.</summary>
    string Kind { get; }

    /// <summary>Gets how many jobs of this kind may run at the same time. The server's configuration may lower or raise it.</summary>
    int MaxConcurrency => 1;

    /// <summary>Gets how many times a job of this kind is tried before it ends as failed.</summary>
    int MaxAttempts => 3;

    /// <summary>
    /// Gets a value indicating whether the jobs are analysis: heavy work for later (thumbnails, fingerprints, loudness), which
    /// waits while a transcode runs and during quiet hours, unless the job is <see cref="BackgroundJobPriority.High"/>.
    /// </summary>
    bool IsAnalysis => true;

    /// <summary>Runs one job.</summary>
    /// <param name="context">The job.</param>
    /// <param name="cancellationToken">Canceled when the server stops or pauses analysis.</param>
    /// <returns>How it ended.</returns>
    Task<BackgroundJobResult> RunAsync(BackgroundJobContext context, CancellationToken cancellationToken);
}
