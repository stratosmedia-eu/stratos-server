// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Storage;

/// <summary>
/// Keeps the <see cref="StorageCredentials"/> of roots, encrypted (DECISIONS.md D-11, security.md). A root
/// stores only the reference it gets back, never the credentials themselves.
/// </summary>
/// <remarks>
/// Nothing that comes out of this store goes into an API response or a log. An API says whether a root
/// has credentials, nothing more.
/// </remarks>
public interface IStorageCredentialStore
{
    /// <summary>Stores credentials under a new reference.</summary>
    /// <param name="credentials">The credentials to keep.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The reference: an opaque name without any part of the credentials.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<string> SaveAsync(StorageCredentials credentials, CancellationToken cancellationToken = default);

    /// <summary>Reads the credentials stored under a reference.</summary>
    /// <param name="reference">A reference from <see cref="SaveAsync"/>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The credentials, or <c>null</c> when nothing usable is stored under the reference: it is unknown, was
    /// deleted, or can no longer be decrypted. A caller that expected credentials must then treat the root
    /// as one that cannot be read, and must not fall back to guest access.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<StorageCredentials?> FindAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>Deletes the credentials stored under a reference.</summary>
    /// <param name="reference">A reference from <see cref="SaveAsync"/>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when credentials were deleted; <c>false</c> when none were stored under the reference.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<bool> DeleteAsync(string reference, CancellationToken cancellationToken = default);
}
