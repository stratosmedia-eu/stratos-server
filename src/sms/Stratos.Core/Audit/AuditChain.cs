// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;

namespace Stratos.Core.Audit;

/// <summary>
/// The hash chain rule (D-33, AUDIT-R1 §3.1): <c>entry_hash = SHA-256(canonical(fields) || prev_hash)</c>, where the canonical
/// form is one JSON object with keys in ordinal order, UTF-8, no white space, versioned by <see cref="SchemaVersion"/>.
/// </summary>
public static class AuditChain
{
    /// <summary>The version of the canonical form written today.</summary>
    public const int SchemaVersion = 1;

    /// <summary>The length of a hash in bytes.</summary>
    public const int HashLength = 32;

    /// <summary>Gets the <c>prev_hash</c> of the first entry ever: 32 zero bytes.</summary>
    public static byte[] GenesisHash => new byte[HashLength];

    /// <summary>
    /// Writes the canonical form of an entry: everything but the two hashes, the redaction flag and the full source address
    /// (<see cref="AuditEntryDraft.FullSourceIp"/>, outside the hash by rule R2).
    /// </summary>
    /// <param name="seq">The sequence number.</param>
    /// <param name="draft">The entry's fields.</param>
    /// <param name="schemaVersion">The version of the form.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Canonical(long seq, AuditEntryDraft draft, int schemaVersion = SchemaVersion)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var buffer = new ArrayBufferWriter<byte>(512);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            // Keys in ordinal order. Times and sequence are numbers; IDs are lower-case "D" GUID text; enums are their lower camel case names.
            writer.WriteStartObject();
            WriteGuid(writer, "actorId", draft.ActorId);
            writer.WriteString("actorKind", Text(draft.ActorKind));
            writer.WriteString("clientFamily", draft.ClientFamily);
            writer.WriteString("correlationId", draft.CorrelationId.ToString("D"));
            writer.WriteString("details", draft.DetailsJson);
            writer.WriteString("eventType", draft.EventType);
            writer.WriteString("id", draft.Id.ToString("D"));
            writer.WriteNumber("occurredAtMs", draft.OccurredAtMs);
            WriteGuid(writer, "profileId", draft.ProfileId);
            writer.WriteString("reasonCode", draft.ReasonCode);
            writer.WriteString("result", Text(draft.Result));
            writer.WriteNumber("schemaVersion", schemaVersion);
            writer.WriteNumber("seq", seq);
            writer.WriteString("serverVersion", draft.ServerVersion);
            writer.WriteString("sourceIp", draft.SourceIp);
            WriteGuid(writer, "subjectId", draft.SubjectId);
            writer.WriteString("subjectType", draft.SubjectType);
            writer.WriteString("trail", Text(draft.Trail));
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>Computes the hash of an entry.</summary>
    /// <param name="seq">The sequence number.</param>
    /// <param name="draft">The entry's fields.</param>
    /// <param name="prevHash">The hash of the entry before.</param>
    /// <param name="schemaVersion">The version of the canonical form.</param>
    /// <returns>The 32-byte hash.</returns>
    public static byte[] ComputeHash(long seq, AuditEntryDraft draft, byte[] prevHash, int schemaVersion = SchemaVersion)
    {
        ArgumentNullException.ThrowIfNull(prevHash);

        var canonical = Canonical(seq, draft, schemaVersion);
        var input = new byte[canonical.Length + prevHash.Length];
        canonical.CopyTo(input, 0);
        prevHash.CopyTo(input, canonical.Length);
        return SHA256.HashData(input);
    }

    /// <summary>Computes the hash of an entry as it is stored now, from its content and its stored link.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The 32-byte hash; equal to <see cref="AuditEntry.EntryHash"/> unless the entry was changed or redacted.</returns>
    public static byte[] ContentHash(AuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return ComputeHash(entry.Seq, entry.Draft, entry.PrevHash, entry.SchemaVersion);
    }

    /// <summary>Checks that an entry's stored hash matches its content and its stored link.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>
    /// <c>true</c> when it matches. The redaction flag does not change the answer (owner's rule R2): a redacted entry no longer
    /// matches, and <see cref="AuditVerifier"/> accepts it only with its <see cref="AuditEventTypes.Redacted"/> entries.
    /// </returns>
    public static bool HashMatches(AuditEntry entry) =>
        CryptographicOperations.FixedTimeEquals(ContentHash(entry), entry.EntryHash);

    private static void WriteGuid(Utf8JsonWriter writer, string name, Guid? value) =>
        writer.WriteString(name, value?.ToString("D"));

    private static string Text<TEnum>(TEnum value)
        where TEnum : struct, Enum =>
        JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}
