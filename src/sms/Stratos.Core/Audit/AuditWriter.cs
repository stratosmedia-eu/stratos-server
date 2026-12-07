// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using System.Net;
using System.Reflection;
using Stratos.Core.Ids;

namespace Stratos.Core.Audit;

/// <summary>The server's <see cref="IAuditWriter"/>.</summary>
/// <param name="store">Keeps the trail.</param>
/// <param name="ids">Makes entry and correlation IDs.</param>
/// <param name="time">The clock.</param>
/// <param name="failures">Reports a failed write.</param>
public sealed class AuditWriter(IAuditStore store, IIdGenerator ids, TimeProvider time, IAuditFailureLog failures) : IAuditWriter
{
    private static readonly string _serverVersion =
        typeof(AuditWriter).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    private long _failed;

    /// <inheritdoc/>
    public long FailedWriteCount => Interlocked.Read(ref _failed);

    /// <inheritdoc/>
    public async Task<bool> WriteAsync(
        AuditTrail trail,
        string eventType,
        AuditResult result,
        AuditActorKind actorKind,
        AuditWriteOptions? details = null,
        CancellationToken cancellationToken = default)
    {
        if (!AuditEventTypes.IsKnown(eventType))
        {
            Interlocked.Increment(ref _failed);
            return false;
        }

        try
        {
            var options = details ?? new AuditWriteOptions();

            // R2: the hashed column holds only the truncated address; the full one stays outside the hash, for failed sign-ins only.
            var fullIp = eventType == AuditEventTypes.SignInFailed && IPAddress.TryParse(options.FullSourceIp, out var full) ? full.ToString() : null;
            var draft = new AuditEntryDraft(
                ids.NewId(), time.GetUtcNow().ToUnixTimeMilliseconds(), trail, eventType, result, options.ReasonCode, actorKind,
                options.ActorId, options.ProfileId, options.SubjectType, options.SubjectId, AuditIp.Truncate(options.SourceIp ?? options.FullSourceIp),
                options.ClientFamily, options.CorrelationId ?? ids.NewId(), options.DetailsJson ?? "{}", _serverVersion, fullIp);
            await store.AppendAsync(draft, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        // The audit write must not fail the caller's operation (OWASP logging failure rule, AUD-01) when the store fails: a
        // database or disk error. A bug (an argument or state error) is not hidden.
        catch (Exception exception) when (exception is DbException or IOException)
        {
            Interlocked.Increment(ref _failed);
            failures.WriteFailed(eventType, exception);
            return false;
        }
    }
}
