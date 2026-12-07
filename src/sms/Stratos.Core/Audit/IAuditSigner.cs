// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>
/// Signs and checks audit checkpoints (AUD-02) with the server key that is active for checkpoints (D-39, key purpose
/// <c>Checkpoint</c>). The host implements it over the server identity; Core never sees key material.
/// </summary>
public interface IAuditSigner
{
    /// <summary>Gets the stable identifier of the server whose checkpoints these are.</summary>
    Guid ServerId { get; }

    /// <summary>Gets the JOSE name of the signing key's algorithm (<c>EdDSA</c>).</summary>
    string Algorithm { get; }

    /// <summary>Gets the key ID of the key that signs checkpoints now.</summary>
    string KeyId { get; }

    /// <summary>Signs data with the checkpoint key.</summary>
    /// <param name="data">The bytes to sign.</param>
    /// <returns>The signature.</returns>
    byte[] Sign(ReadOnlySpan<byte> data);

    /// <summary>Checks a signature against one of the server's keys, active or not.</summary>
    /// <param name="algorithm">The algorithm the checkpoint names.</param>
    /// <param name="keyId">The key ID the checkpoint names.</param>
    /// <param name="data">The bytes that were signed.</param>
    /// <param name="signature">The signature.</param>
    /// <returns><c>true</c> when the server has that key and it made <paramref name="signature"/> for <paramref name="data"/>.</returns>
    bool Verify(string algorithm, string keyId, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature);
}
