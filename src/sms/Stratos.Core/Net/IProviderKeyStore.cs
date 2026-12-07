// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Net;

/// <summary>
/// Keeps the API keys that an admin enters for outside metadata providers (TMDb first), encrypted at rest
/// (DECISIONS.md D-08, D-25, security.md). A stored key wins over one from the configuration.
/// </summary>
/// <remarks>Nothing that comes out of this store goes into an API response, a log, or a URL.</remarks>
public interface IProviderKeyStore
{
    /// <summary>Tells whether a key is stored for a provider, without decrypting it.</summary>
    /// <param name="providerId">The provider's identifier, for example <c>tmdb</c>.</param>
    /// <returns><c>true</c> when a key is stored.</returns>
    bool Contains(string providerId);

    /// <summary>Reads the key stored for a provider.</summary>
    /// <param name="providerId">The provider's identifier.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The key, or <c>null</c> when none is stored or it can no longer be decrypted.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<string?> FindAsync(string providerId, CancellationToken cancellationToken = default);

    /// <summary>Stores a key for a provider, replacing an earlier one.</summary>
    /// <param name="providerId">The provider's identifier.</param>
    /// <param name="apiKey">The key to keep.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task SaveAsync(string providerId, string apiKey, CancellationToken cancellationToken = default);

    /// <summary>Deletes the key stored for a provider.</summary>
    /// <param name="providerId">The provider's identifier.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when a key was deleted; <c>false</c> when none was stored.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<bool> DeleteAsync(string providerId, CancellationToken cancellationToken = default);
}
