// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Audit;

namespace Stratos.Core.Database.Rows;

/// <summary>A row of <c>audit_entries</c> (AUD-01). See <see cref="LibraryRow"/> for why rows are shared.</summary>
public sealed class AuditEntryRow
{
    /// <summary>The columns in the order of the insert, for both providers.</summary>
    public const string Columns =
        "id, seq, occurred_at_ms, trail, event_type, result, reason_code, actor_kind, actor_id, profile_id, subject_type, subject_id, "
        + "source_ip, client_family, correlation_id, details, prev_hash, entry_hash, redacted, schema_version, server_version, source_ip_full";

    /// <summary>The parameters matching <see cref="Columns"/>.</summary>
    public const string Parameters =
        "@Id, @Seq, @OccurredAtMs, @Trail, @EventType, @Result, @ReasonCode, @ActorKind, @ActorId, @ProfileId, @SubjectType, @SubjectId, "
        + "@SourceIp, @ClientFamily, @CorrelationId, @Details, @PrevHash, @EntryHash, @Redacted, @SchemaVersion, @ServerVersion, @SourceIpFull";

    /// <summary>Gets or sets the identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the sequence number.</summary>
    public long Seq { get; set; }

    /// <summary>Gets or sets when it happened, epoch milliseconds.</summary>
    public long OccurredAtMs { get; set; }

    /// <summary>Gets or sets the trail, as stored (<see cref="EnumText"/>).</summary>
    public required string Trail { get; set; }

    /// <summary>Gets or sets the event type.</summary>
    public required string EventType { get; set; }

    /// <summary>Gets or sets the result, as stored (<see cref="EnumText"/>).</summary>
    public required string Result { get; set; }

    /// <summary>Gets or sets the reason code.</summary>
    public string? ReasonCode { get; set; }

    /// <summary>Gets or sets the actor kind, as stored (<see cref="EnumText"/>).</summary>
    public required string ActorKind { get; set; }

    /// <summary>Gets or sets the actor's account.</summary>
    public Guid? ActorId { get; set; }

    /// <summary>Gets or sets the actor's profile.</summary>
    public Guid? ProfileId { get; set; }

    /// <summary>Gets or sets the kind of the object acted on.</summary>
    public string? SubjectType { get; set; }

    /// <summary>Gets or sets the object acted on.</summary>
    public Guid? SubjectId { get; set; }

    /// <summary>Gets or sets the source address.</summary>
    public string? SourceIp { get; set; }

    /// <summary>Gets or sets the full source address of a failed sign-in, outside the hash (R2).</summary>
    public string? SourceIpFull { get; set; }

    /// <summary>Gets or sets the client family.</summary>
    public string? ClientFamily { get; set; }

    /// <summary>Gets or sets the correlation ID.</summary>
    public Guid CorrelationId { get; set; }

    /// <summary>Gets or sets the details JSON text.</summary>
    public required string Details { get; set; }

    /// <summary>Gets or sets the previous entry's hash.</summary>
    public required byte[] PrevHash { get; set; }

    /// <summary>Gets or sets this entry's hash.</summary>
    public required byte[] EntryHash { get; set; }

    /// <summary>Gets or sets whether personal fields were rewritten.</summary>
    public bool Redacted { get; set; }

    /// <summary>Gets or sets the canonical form's version.</summary>
    public int SchemaVersion { get; set; }

    /// <summary>Gets or sets the server version.</summary>
    public required string ServerVersion { get; set; }

    /// <summary>Makes a row from an entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The row.</returns>
    public static AuditEntryRow From(AuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var draft = entry.Draft;
        return new AuditEntryRow
        {
            Id = draft.Id,
            Seq = entry.Seq,
            OccurredAtMs = draft.OccurredAtMs,
            Trail = EnumText.ToText(draft.Trail),
            EventType = draft.EventType,
            Result = EnumText.ToText(draft.Result),
            ReasonCode = draft.ReasonCode,
            ActorKind = EnumText.ToText(draft.ActorKind),
            ActorId = draft.ActorId,
            ProfileId = draft.ProfileId,
            SubjectType = draft.SubjectType,
            SubjectId = draft.SubjectId,
            SourceIp = draft.SourceIp,
            SourceIpFull = draft.FullSourceIp,
            ClientFamily = draft.ClientFamily,
            CorrelationId = draft.CorrelationId,
            Details = draft.DetailsJson,
            PrevHash = entry.PrevHash,
            EntryHash = entry.EntryHash,
            Redacted = entry.Redacted,
            SchemaVersion = entry.SchemaVersion,
            ServerVersion = draft.ServerVersion,
        };
    }

    /// <summary>Makes the entry.</summary>
    /// <returns>The entry.</returns>
    public AuditEntry ToEntity() => new(
        Seq,
        new AuditEntryDraft(
            Id, OccurredAtMs, EnumText.Parse<AuditTrail>(Trail), EventType, EnumText.Parse<AuditResult>(Result), ReasonCode,
            EnumText.Parse<AuditActorKind>(ActorKind), ActorId, ProfileId, SubjectType, SubjectId, SourceIp, ClientFamily,
            CorrelationId, Details, ServerVersion, SourceIpFull),
        PrevHash,
        EntryHash,
        Redacted,
        SchemaVersion);
}
