// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.IdentityModel.Tokens;

namespace Stratos.MediaServer.Identity.Tokens;

/// <summary>
/// Hands out <see cref="EdDsaSignatureProvider"/> for the server's Ed25519 key and refuses every other
/// combination of key and algorithm, so a token cannot make the server verify with a different algorithm
/// (<c>alg: none</c>, or HS256 with the public key as the secret).
/// </summary>
internal sealed class EdDsaCryptoProviderFactory : CryptoProviderFactory
{
    /// <summary>Gets the single instance; the factory has no state.</summary>
    public static EdDsaCryptoProviderFactory Instance { get; } = new();

    /// <inheritdoc/>
    public override bool IsSupportedAlgorithm(string algorithm, SecurityKey key) =>
        key is EdDsaSecurityKey && string.Equals(algorithm, EdDsaSecurityKey.Algorithm, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override SignatureProvider CreateForSigning(SecurityKey key, string algorithm) => Create(key, algorithm, willCreateSignatures: true);

    /// <inheritdoc/>
    public override SignatureProvider CreateForSigning(SecurityKey key, string algorithm, bool cacheProvider) => Create(key, algorithm, willCreateSignatures: true);

    /// <inheritdoc/>
    public override SignatureProvider CreateForVerifying(SecurityKey key, string algorithm) => Create(key, algorithm, willCreateSignatures: false);

    /// <inheritdoc/>
    public override SignatureProvider CreateForVerifying(SecurityKey key, string algorithm, bool cacheProvider) => Create(key, algorithm, willCreateSignatures: false);

    /// <inheritdoc/>
    public override void ReleaseSignatureProvider(SignatureProvider signatureProvider) => signatureProvider?.Dispose();

    private static EdDsaSignatureProvider Create(SecurityKey key, string algorithm, bool willCreateSignatures)
    {
        if (key is not EdDsaSecurityKey edKey || !string.Equals(algorithm, EdDsaSecurityKey.Algorithm, StringComparison.Ordinal))
        {
            throw new NotSupportedException($"Algorithm '{algorithm}' is not supported for this key.");
        }

        return new EdDsaSignatureProvider(edKey, algorithm, willCreateSignatures);
    }
}
