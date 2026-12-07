// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Audit;
using Stratos.MediaServer.Identity;

namespace Stratos.MediaServer.Audit;

/// <summary>
/// Signs audit checkpoints with the server key active for <see cref="KeyPurpose.Checkpoint"/> (AUD-02, D-39), and checks them
/// with any key of the ring by its key ID, so checkpoints signed before a key change still verify. No key material leaves the identity.
/// </summary>
/// <param name="identity">The server identity and its key ring.</param>
internal sealed class AuditCheckpointSigner(IServerIdentity identity) : IAuditSigner
{
    /// <summary>The JOSE name of the ring's algorithm (Ed25519).</summary>
    private const string EdDsa = "EdDSA";

    /// <inheritdoc/>
    public Guid ServerId => identity.Id;

    /// <inheritdoc/>
    public string Algorithm => EdDsa;

    /// <inheritdoc/>
    public string KeyId => identity.KeyIdFor(KeyPurpose.Checkpoint);

    /// <inheritdoc/>
    public byte[] Sign(ReadOnlySpan<byte> data) => identity.Sign(KeyPurpose.Checkpoint, data);

    /// <inheritdoc/>
    public bool Verify(string algorithm, string keyId, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) =>
        string.Equals(algorithm, EdDsa, StringComparison.Ordinal) && identity.Verify(keyId, data, signature);
}
