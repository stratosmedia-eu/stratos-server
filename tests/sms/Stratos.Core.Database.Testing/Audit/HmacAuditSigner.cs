// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using Stratos.Core.Audit;

namespace Stratos.Core.Database.Testing.Audit;

/// <summary>
/// A stand-in for the server's checkpoint key in tests of the verifier's rules: HMAC-SHA-256 with a random key per instance, so a
/// second instance is "another key". The real Ed25519 signer is tested in the host's tests.
/// </summary>
/// <param name="serverId">The server the checkpoints belong to.</param>
public sealed class HmacAuditSigner(Guid serverId) : IAuditSigner
{
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

    /// <summary>Initializes a new instance of the <see cref="HmacAuditSigner"/> class for a new server.</summary>
    public HmacAuditSigner()
        : this(Guid.CreateVersion7())
    {
    }

    /// <inheritdoc/>
    public Guid ServerId => serverId;

    /// <inheritdoc/>
    public string Algorithm => "HS256";

    /// <inheritdoc/>
    public string KeyId => Convert.ToHexStringLower(SHA256.HashData(_key))[..16];

    /// <inheritdoc/>
    public byte[] Sign(ReadOnlySpan<byte> data) => HMACSHA256.HashData(_key, data);

    /// <inheritdoc/>
    public bool Verify(string algorithm, string keyId, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) =>
        algorithm == Algorithm && keyId == KeyId && CryptographicOperations.FixedTimeEquals(Sign(data), signature);
}
