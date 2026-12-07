// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using Stratos.Core.Ids;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Jobs;

namespace Stratos.Core.Jobs;

/// <summary>The server's <see cref="IBackgroundJobQueue"/> (TRK-01): stores the job and wakes the runner.</summary>
/// <param name="store">Keeps the jobs.</param>
/// <param name="kinds">The kinds the plugins handle, for the number of attempts.</param>
/// <param name="signal">Wakes the runner.</param>
/// <param name="ids">Creates the identifiers.</param>
/// <param name="time">The clock.</param>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "'Job queue' is the term of the plan (TRK) and the GLOSSARY; the type is not a .NET Queue collection.")]
public sealed class BackgroundJobQueue(
    IBackgroundJobStore store, BackgroundJobKinds kinds, BackgroundJobSignal signal, IIdGenerator ids, TimeProvider time) : IBackgroundJobQueue
{
    /// <inheritdoc/>
    public async Task<Guid> EnqueueAsync(BackgroundJobRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!BackgroundJobKinds.IsValidKind(request.Kind))
        {
            throw new ArgumentException(
                "A job kind is 1 to 100 lowercase letters, digits, '.' and '-', starting with a letter.", nameof(request));
        }

        if (request.Payload is { Length: > BackgroundJobRequest.MaxPayloadLength })
        {
            throw new ArgumentException($"A job payload has at most {BackgroundJobRequest.MaxPayloadLength} characters.", nameof(request));
        }

        var now = time.GetUtcNow();
        var job = new BackgroundJob(
            ids.NewId(), request.Kind, request.ItemId, request.Priority, BackgroundJobState.Queued, request.Payload, 0, kinds.MaxAttempts(request.Kind), null, now, now);
        var id = await store.EnqueueAsync(job, cancellationToken).ConfigureAwait(false);
        signal.Set();
        return id;
    }
}
