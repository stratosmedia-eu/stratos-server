// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;

namespace Stratos.Core.Storage;

/// <summary>Resolves roots through the <see cref="IStorageCredentialStore"/>.</summary>
/// <param name="credentials">The store that holds the logons.</param>
public sealed class StorageRootResolver(IStorageCredentialStore credentials) : IStorageRootResolver
{
    /// <inheritdoc/>
    public async ValueTask<StorageRoot> ResolveAsync(LibraryRoot root, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(root);

        var logon = root.CredentialsRef is { } reference
            ? await credentials.FindAsync(reference, cancellationToken).ConfigureAwait(false)
            : null;
        return StorageRoot.From(root, logon);
    }
}
