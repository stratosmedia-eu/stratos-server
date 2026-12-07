// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.IdentityModel.Tokens;

namespace Stratos.MediaServer.Identity.Tokens;

/// <summary>
/// Signs and verifies JWS data with the server's Ed25519 key (<c>alg: EdDSA</c>). Microsoft.IdentityModel has
/// no EdDSA of its own (security.md), so this adapts <see cref="IServerIdentity"/> to its provider model.
/// </summary>
internal sealed class EdDsaSignatureProvider : SignatureProvider
{
    private readonly IServerIdentity _identity;

    /// <summary>Initializes a provider for one key.</summary>
    /// <param name="key">The server key.</param>
    /// <param name="algorithm">The JWS algorithm name; only <c>EdDSA</c> is accepted.</param>
    /// <param name="willCreateSignatures"><c>true</c> to sign, <c>false</c> to verify only.</param>
    /// <exception cref="ArgumentException">Thrown when the algorithm is not <c>EdDSA</c>.</exception>
    public EdDsaSignatureProvider(EdDsaSecurityKey key, string algorithm, bool willCreateSignatures)
        : base(key, algorithm)
    {
        if (!string.Equals(algorithm, EdDsaSecurityKey.Algorithm, StringComparison.Ordinal))
        {
            throw new ArgumentException($"Only {EdDsaSecurityKey.Algorithm} is supported.", nameof(algorithm));
        }

        _identity = key.Identity;
        WillCreateSignatures = willCreateSignatures;
    }

    /// <inheritdoc/>
    public override byte[] Sign(byte[] input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Sign(new ReadOnlySpan<byte>(input));
    }

    private byte[] Sign(ReadOnlySpan<byte> data)
    {
        if (!WillCreateSignatures)
        {
            throw new InvalidOperationException("This provider was created to verify only.");
        }

        return _identity.Sign(data);
    }

    /// <inheritdoc/>
    public override bool Sign(ReadOnlySpan<byte> data, Span<byte> destination, out int bytesWritten)
    {
        var signature = Sign(data);
        if (destination.Length < signature.Length)
        {
            bytesWritten = 0;
            return false;
        }

        signature.CopyTo(destination);
        bytesWritten = signature.Length;
        return true;
    }

    /// <inheritdoc/>
    public override bool Verify(byte[] input, byte[] signature)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(signature);
        return Verify(input, signature.AsSpan());
    }

    /// <inheritdoc/>
    public override bool Verify(byte[] input, int inputOffset, int inputLength, byte[] signature, int signatureOffset, int signatureLength)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(signature);
        return Verify(
            input.AsSpan(inputOffset, inputLength),
            signature.AsSpan(signatureOffset, signatureLength));
    }

    private bool Verify(ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) => _identity.Verify(data, signature);

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // Nothing to release: the key belongs to the identity.
    }
}
