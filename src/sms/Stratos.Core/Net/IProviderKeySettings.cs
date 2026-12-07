// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Net;

/// <summary>
/// An outside metadata provider whose API key the admin can set in the server settings. The admin routes find
/// it by <see cref="ProviderId"/>.
/// </summary>
public interface IProviderKeySettings
{
    /// <summary>Gets the provider's identifier, the name in <see cref="IProviderKeyStore"/> and in the route.</summary>
    string ProviderId { get; }

    /// <summary>Gets a value that tells whether the server's configuration (not the settings) holds a key for this provider.</summary>
    bool HasConfiguredKey { get; }

    /// <summary>Checks a key with one call to the provider.</summary>
    /// <param name="apiKey">The candidate key.</param>
    /// <param name="cancellationToken">Token to cancel the call.</param>
    /// <returns>Success, or a validation error when the provider rejects the key, or an unprocessable error when it cannot be reached.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result> CheckKeyAsync(string apiKey, CancellationToken cancellationToken = default);
}
