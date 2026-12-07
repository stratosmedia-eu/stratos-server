// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
namespace Stratos.Plugin.Abstractions.Jobs;

/// <summary>
/// The server's persistent background job queue (TRK-01), for work that takes long and can wait: trickplay thumbnails,
/// intro detection, loudness analysis. Plugins ask for it in their services and enqueue jobs; the server runs each job with
/// the <see cref="IBackgroundJobHandler"/> of its kind, keeps it across restarts, and retries it when it fails.
/// </summary>
/// <remarks>
/// The queue holds at most one waiting or running job per kind and item: enqueueing the same work again returns the job
/// that is already there. A job whose kind has no handler (its plugin is off) waits until the handler is back.
/// </remarks>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "'Job queue' is the term of the plan (TRK) and the GLOSSARY; the type is not a .NET Queue collection.")]
public interface IBackgroundJobQueue
{
    /// <summary>Puts a job into the queue.</summary>
    /// <param name="request">The job.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The identifier of the job: a new one, or the one already waiting or running for the same kind and item.</returns>
    /// <exception cref="ArgumentException">Thrown when the kind or the payload breaks its rule (<see cref="BackgroundJobRequest"/>).</exception>
    Task<Guid> EnqueueAsync(BackgroundJobRequest request, CancellationToken cancellationToken = default);
}
