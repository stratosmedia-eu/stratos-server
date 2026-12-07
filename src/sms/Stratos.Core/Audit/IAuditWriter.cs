// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>
/// Writes audit entries for the rest of the server (D-33). It never throws into the caller: a failed write is reported to the
/// <see cref="IAuditFailureLog"/> and counted, and the caller's operation goes on (OWASP: a logging failure must not crash or leak).
/// </summary>
public interface IAuditWriter
{
    /// <summary>Gets how many writes have failed since the server started.</summary>
    long FailedWriteCount { get; }

    /// <summary>Writes an entry with the host clock, a correlation ID, and the server version.</summary>
    /// <param name="trail">The trail.</param>
    /// <param name="eventType">A name from <see cref="AuditEventTypes"/>.</param>
    /// <param name="result">How it ended.</param>
    /// <param name="actorKind">Who did it.</param>
    /// <param name="details">The write's optional fields.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the entry was stored, <c>false</c> when the write failed or the event type is unknown.</returns>
    Task<bool> WriteAsync(
        AuditTrail trail,
        string eventType,
        AuditResult result,
        AuditActorKind actorKind,
        AuditWriteOptions? details = null,
        CancellationToken cancellationToken = default);
}
