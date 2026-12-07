// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Stratos.Core.Results;

namespace Stratos.Core.Audit;

/// <summary>
/// The signed form of an <see cref="AuditCheckpoint"/> and the file an admin keeps off the server. The signed form is one JSON
/// object with keys in ordinal order, UTF-8, no white space (the rule of <see cref="AuditChain"/>), and starts with a fixed
/// type name, so a checkpoint signature can never be read as a signature over something else.
/// </summary>
public static class AuditCheckpoints
{
    /// <summary>The version of the signed form written today.</summary>
    public const int SchemaVersion = 1;

    /// <summary>The type name inside the signed form.</summary>
    public const string TypeName = "stratos.audit.checkpoint";

    private static readonly JsonSerializerOptions _fileOptions = new() { WriteIndented = true };

    /// <summary>Writes the bytes a checkpoint signs.</summary>
    /// <param name="seq">The head's sequence number.</param>
    /// <param name="headHash">The head's hash.</param>
    /// <param name="occurredAtMs">When it is signed.</param>
    /// <param name="serverId">The server.</param>
    /// <param name="schemaVersion">The version of the form.</param>
    /// <param name="redactedCount">How many entries up to the head are redacted.</param>
    /// <param name="algorithm">The signing algorithm.</param>
    /// <param name="keyId">The signing key's ID.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] SignedBytes(
        long seq, byte[] headHash, long occurredAtMs, Guid serverId, int schemaVersion, int redactedCount, string algorithm, string keyId)
    {
        ArgumentNullException.ThrowIfNull(headHash);

        var buffer = new ArrayBufferWriter<byte>(256);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("alg", algorithm);
            writer.WriteString("headHash", Convert.ToHexStringLower(headHash));
            writer.WriteString("kid", keyId);
            writer.WriteNumber("occurredAtMs", occurredAtMs);
            writer.WriteNumber("redactedCount", redactedCount);
            writer.WriteNumber("schemaVersion", schemaVersion);
            writer.WriteNumber("seq", seq);
            writer.WriteString("serverId", serverId.ToString("D"));
            writer.WriteString("type", TypeName);
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>Writes the bytes a stored checkpoint signed.</summary>
    /// <param name="checkpoint">The checkpoint.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] SignedBytes(AuditCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);

        return SignedBytes(
            checkpoint.Seq, checkpoint.HeadHash, checkpoint.OccurredAtMs, checkpoint.ServerId, checkpoint.SchemaVersion,
            checkpoint.RedactedCount, checkpoint.Algorithm, checkpoint.KeyId);
    }

    /// <summary>Signs the head of the chain.</summary>
    /// <param name="id">The new checkpoint's identifier.</param>
    /// <param name="head">The head.</param>
    /// <param name="occurredAtMs">The time of signing, epoch milliseconds UTC.</param>
    /// <param name="signer">The checkpoint key.</param>
    /// <returns>The signed checkpoint.</returns>
    public static AuditCheckpoint Sign(Guid id, AuditHead head, long occurredAtMs, IAuditSigner signer)
    {
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(signer);

        var algorithm = signer.Algorithm;
        var keyId = signer.KeyId;
        var signed = SignedBytes(head.Seq, head.Hash, occurredAtMs, signer.ServerId, SchemaVersion, head.RedactedCount, algorithm, keyId);
        return new AuditCheckpoint(
            id, head.Seq, head.Hash, occurredAtMs, signer.ServerId, SchemaVersion, head.RedactedCount, algorithm, keyId, signer.Sign(signed));
    }

    /// <summary>Writes a checkpoint as the file an admin keeps off the server.</summary>
    /// <param name="checkpoint">The checkpoint.</param>
    /// <returns>The file's JSON text: public data only (hashes, key ID, signature).</returns>
    public static string ToFile(AuditCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);

        return JsonSerializer.Serialize(
            new CheckpointFile(
                checkpoint.Id, checkpoint.Seq, Convert.ToHexStringLower(checkpoint.HeadHash), checkpoint.OccurredAtMs, checkpoint.ServerId,
                checkpoint.SchemaVersion, checkpoint.RedactedCount, checkpoint.Algorithm, checkpoint.KeyId, Convert.ToBase64String(checkpoint.Signature)),
            _fileOptions);
    }

    /// <summary>Reads a checkpoint file.</summary>
    /// <param name="text">The file's text.</param>
    /// <returns>The checkpoint, or <see cref="AuditErrors.CheckpointFileInvalid"/> when the text is not one.</returns>
    public static Result<AuditCheckpoint> FromFile(string text)
    {
        try
        {
            var file = JsonSerializer.Deserialize<CheckpointFile>(text, _fileOptions);
            if (file?.HeadHash is not { Length: AuditChain.HashLength * 2 } || file.Algorithm is not { Length: > 0 } || file.KeyId is not { Length: > 0 } || file.Signature is null)
            {
                return AuditErrors.CheckpointFileInvalid;
            }

            return new AuditCheckpoint(
                file.Id, file.Seq, Convert.FromHexString(file.HeadHash), file.OccurredAtMs, file.ServerId, file.SchemaVersion, file.RedactedCount,
                file.Algorithm, file.KeyId, Convert.FromBase64String(file.Signature));
        }
        catch (Exception exception) when (exception is JsonException or FormatException)
        {
            return AuditErrors.CheckpointFileInvalid;
        }
    }

    private sealed record CheckpointFile(
        [property: JsonPropertyName("id")] Guid Id,
        [property: JsonPropertyName("seq")] long Seq,
        [property: JsonPropertyName("headHash")] string? HeadHash,
        [property: JsonPropertyName("occurredAtMs")] long OccurredAtMs,
        [property: JsonPropertyName("serverId")] Guid ServerId,
        [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
        [property: JsonPropertyName("redactedCount")] int RedactedCount,
        [property: JsonPropertyName("alg")] string? Algorithm,
        [property: JsonPropertyName("kid")] string? KeyId,
        [property: JsonPropertyName("signature")] string? Signature);
}
