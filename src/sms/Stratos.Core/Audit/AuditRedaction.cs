// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Stratos.Core.Audit;

/// <summary>
/// The record every redaction leaves (owner's rule R3, 2026-10-21): whoever rewrites an entry's personal fields (the erasure,
/// AUD-06) sets <see cref="AuditEntry.Redacted"/>, keeps <see cref="AuditEntry.EntryHash"/>, and appends in the same transaction
/// a basic <see cref="AuditEventTypes.Redacted"/> entry whose details come from <see cref="Details"/>. The verifier accepts a
/// redacted entry only when its records lead from the stored hash to the hash of what the row holds now.
/// </summary>
public static class AuditRedaction
{
    /// <summary>The kind of a redaction made by a GDPR erasure.</summary>
    public const string Erasure = "erasure";

    /// <summary>Makes the details of an <see cref="AuditEventTypes.Redacted"/> entry.</summary>
    /// <param name="before">The entry as it was.</param>
    /// <param name="after">The entry with its fields rewritten (same sequence number and link).</param>
    /// <param name="kind">Why.</param>
    /// <returns>The details JSON text.</returns>
    public static string Details(AuditEntry before, AuditEntry after, string kind)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        if (before.Seq != after.Seq)
        {
            throw new ArgumentException("A redaction keeps the sequence number.", nameof(after));
        }

        return JsonSerializer.Serialize(new
        {
            kind,
            newHash = Convert.ToHexStringLower(AuditChain.ContentHash(after)),
            oldHash = Convert.ToHexStringLower(AuditChain.ContentHash(before)),
            seq = before.Seq,
        });
    }

    /// <summary>Reads the record of an <see cref="AuditEventTypes.Redacted"/> entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="record">The record, when the entry is one.</param>
    /// <returns><c>true</c> when the entry is an unredacted <see cref="AuditEventTypes.Redacted"/> entry with well-formed details.</returns>
    public static bool TryRead(AuditEntry entry, [NotNullWhen(true)] out AuditRedactionRecord? record)
    {
        ArgumentNullException.ThrowIfNull(entry);

        record = null;
        if (entry.Redacted || entry.Draft.EventType != AuditEventTypes.Redacted)
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(entry.Draft.DetailsJson);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("seq", out var seq) || !seq.TryGetInt64(out var target)
                || !root.TryGetProperty("kind", out var kind) || kind.GetString() is not { Length: > 0 } kindText
                || !TryHash(root, "oldHash", out var oldHash) || !TryHash(root, "newHash", out var newHash))
            {
                return false;
            }

            record = new AuditRedactionRecord(target, kindText, oldHash, newHash);
            return true;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    private static bool TryHash(JsonElement root, string name, out byte[] hash)
    {
        hash = [];
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: AuditChain.HashLength * 2 } text)
        {
            return false;
        }

        try
        {
            hash = Convert.FromHexString(text);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
