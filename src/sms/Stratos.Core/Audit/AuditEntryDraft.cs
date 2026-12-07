// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>What the caller says about an event; the store adds the sequence number and the hashes.</summary>
/// <param name="Id">The entry's identifier (UUIDv7).</param>
/// <param name="OccurredAtMs">When it happened, epoch milliseconds UTC.</param>
/// <param name="Trail">The trail it belongs to.</param>
/// <param name="EventType">A name from <see cref="AuditEventTypes"/>.</param>
/// <param name="Result">How it ended.</param>
/// <param name="ReasonCode">A short code, never free text from a user.</param>
/// <param name="ActorKind">Who did it.</param>
/// <param name="ActorId">The account that did it, if any.</param>
/// <param name="ProfileId">The profile that did it, if any.</param>
/// <param name="SubjectType">The kind of object acted on (library, root, plugin, key, …).</param>
/// <param name="SubjectId">The object acted on.</param>
/// <param name="SourceIp">The truncated source address (IPv4 /24, IPv6 /48); part of the hash (owner's rule R2).</param>
/// <param name="ClientFamily">The browser or app family only, never the full user agent.</param>
/// <param name="CorrelationId">Links the entry to its request and to other entries.</param>
/// <param name="DetailsJson">A JSON object text with allowlisted keys; <c>{}</c> when there are none.</param>
/// <param name="ServerVersion">The version of the server that wrote the entry.</param>
/// <param name="FullSourceIp">
/// The full source address, kept only on <see cref="AuditEventTypes.SignInFailed"/> until the retention job clears it after
/// its 30 days. It is <b>not</b> part of the hash (R2), so clearing it changes nothing the chain proves.
/// </param>
public sealed record AuditEntryDraft(
    Guid Id,
    long OccurredAtMs,
    AuditTrail Trail,
    string EventType,
    AuditResult Result,
    string? ReasonCode,
    AuditActorKind ActorKind,
    Guid? ActorId,
    Guid? ProfileId,
    string? SubjectType,
    Guid? SubjectId,
    string? SourceIp,
    string? ClientFamily,
    Guid CorrelationId,
    string DetailsJson,
    string ServerVersion,
    string? FullSourceIp = null);
