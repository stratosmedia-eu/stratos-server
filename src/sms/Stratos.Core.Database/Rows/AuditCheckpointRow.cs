// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Audit;

namespace Stratos.Core.Database.Rows;

/// <summary>A row of <c>audit_checkpoints</c> (AUD-02). See <see cref="LibraryRow"/> for why rows are shared.</summary>
public sealed class AuditCheckpointRow
{
    /// <summary>The columns in the order of the insert, for both providers.</summary>
    public const string Columns = "id, seq, head_hash, occurred_at_ms, server_id, schema_version, redacted_count, alg, kid, signature";

    /// <summary>The columns read back, named as the properties.</summary>
    public const string Select =
        "id AS Id, seq AS Seq, head_hash AS HeadHash, occurred_at_ms AS OccurredAtMs, server_id AS ServerId, schema_version AS SchemaVersion, "
        + "redacted_count AS RedactedCount, alg AS Algorithm, kid AS KeyId, signature AS Signature";

    /// <summary>The parameters matching <see cref="Columns"/>.</summary>
    public const string Parameters = "@Id, @Seq, @HeadHash, @OccurredAtMs, @ServerId, @SchemaVersion, @RedactedCount, @Algorithm, @KeyId, @Signature";

    /// <summary>Gets or sets the identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the sequence number of the signed head.</summary>
    public long Seq { get; set; }

    /// <summary>Gets or sets the signed head's hash.</summary>
    public required byte[] HeadHash { get; set; }

    /// <summary>Gets or sets when it was signed, epoch milliseconds.</summary>
    public long OccurredAtMs { get; set; }

    /// <summary>Gets or sets the server that signed it.</summary>
    public Guid ServerId { get; set; }

    /// <summary>Gets or sets the version of the signed form.</summary>
    public int SchemaVersion { get; set; }

    /// <summary>Gets or sets how many entries up to the head were redacted.</summary>
    public int RedactedCount { get; set; }

    /// <summary>Gets or sets the signing algorithm.</summary>
    public required string Algorithm { get; set; }

    /// <summary>Gets or sets the signing key's ID.</summary>
    public required string KeyId { get; set; }

    /// <summary>Gets or sets the signature.</summary>
    public required byte[] Signature { get; set; }

    /// <summary>Makes a row from a checkpoint.</summary>
    /// <param name="checkpoint">The checkpoint.</param>
    /// <returns>The row.</returns>
    public static AuditCheckpointRow From(AuditCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);

        return new AuditCheckpointRow
        {
            Id = checkpoint.Id,
            Seq = checkpoint.Seq,
            HeadHash = checkpoint.HeadHash,
            OccurredAtMs = checkpoint.OccurredAtMs,
            ServerId = checkpoint.ServerId,
            SchemaVersion = checkpoint.SchemaVersion,
            RedactedCount = checkpoint.RedactedCount,
            Algorithm = checkpoint.Algorithm,
            KeyId = checkpoint.KeyId,
            Signature = checkpoint.Signature,
        };
    }

    /// <summary>Makes the checkpoint.</summary>
    /// <returns>The checkpoint.</returns>
    public AuditCheckpoint ToEntity() =>
        new(Id, Seq, HeadHash, OccurredAtMs, ServerId, SchemaVersion, RedactedCount, Algorithm, KeyId, Signature);
}
