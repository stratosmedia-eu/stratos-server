// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;

namespace Stratos.Core.Storage;

/// <summary>
/// Turns a library root into the storage root a provider reads, with the logon stored for it.
/// </summary>
/// <remarks>Every reader of library files goes through this, so a share that needs a password works everywhere.</remarks>
public interface IStorageRootResolver
{
    /// <summary>Resolves a library root.</summary>
    /// <param name="root">The library root.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The storage root. Its credentials are <c>null</c> when the root has no reference, or when the reference finds nothing
    /// (a missing or unreadable secret reads as "no credentials", and the provider then reports the share as it is).
    /// </returns>
    ValueTask<StorageRoot> ResolveAsync(LibraryRoot root, CancellationToken cancellationToken = default);
}
