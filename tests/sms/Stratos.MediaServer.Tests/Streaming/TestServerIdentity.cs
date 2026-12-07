// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSec.Cryptography;
using Stratos.MediaServer.Identity;

namespace Stratos.MediaServer.Tests.Streaming;

/// <summary>An in-memory server identity with a fresh Ed25519 key, for unit tests of what the server signs.</summary>
internal sealed class TestServerIdentity : IServerIdentity, IDisposable
{
    private readonly Key _key = Key.Create(SignatureAlgorithm.Ed25519);

    /// <inheritdoc/>
    public Guid Id { get; } = Guid.CreateVersion7();

    /// <inheritdoc/>
    public string PublicKey => Convert.ToBase64String(_key.PublicKey.Export(KeyBlobFormat.RawPublicKey));

    /// <inheritdoc/>
    public Key IdentityKey => _key;

    public byte[] Sign(ReadOnlySpan<byte> data) => SignatureAlgorithm.Ed25519.Sign(_key, data);

    /// <inheritdoc/>
    public bool Verify(ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) => SignatureAlgorithm.Ed25519.Verify(_key.PublicKey, data, signature);

    /// <summary>Gets the key ID of the one key, which signs for every purpose here.</summary>
    public string KeyId => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(_key.PublicKey.Export(KeyBlobFormat.RawPublicKey)))[..16];

    /// <inheritdoc/>
    public byte[] Sign(KeyPurpose purpose, ReadOnlySpan<byte> data) => Sign(data);

    /// <inheritdoc/>
    public string KeyIdFor(KeyPurpose purpose) => KeyId;

    /// <inheritdoc/>
    public bool Verify(string keyId, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) =>
        string.Equals(keyId, KeyId, StringComparison.Ordinal) && Verify(data, signature);

    /// <inheritdoc/>
    public void Dispose() => _key.Dispose();
}
