// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Storage;

/// <summary>
/// A root as a storage provider needs it: the provider kind, the location, and the credentials to read
/// it (GLOSSARY: root, storage credentials).
/// </summary>
/// <param name="Kind">The kind of storage provider that reads the root.</param>
/// <param name="Location">
/// The location in the form of its kind: an absolute path for <see cref="StorageKind.Local"/>, an
/// <c>smb://host/share/path</c> URL without credentials for <see cref="StorageKind.Smb"/>.
/// </param>
/// <param name="Credentials">
/// The credentials for a root on a network share, or <c>null</c> to read it as guest. Unused by local roots.
/// </param>
/// <remarks>
/// It exists next to <see cref="LibraryRoot"/> so that a location can be read before it belongs to a
/// library (the folder browser, "test this address"). The form of the location is the provider's to check.
/// </remarks>
public sealed record StorageRoot(StorageKind Kind, string Location, StorageCredentials? Credentials = null)
{
    /// <summary>Creates the storage view of a library root.</summary>
    /// <param name="root">The library root.</param>
    /// <param name="credentials">The stored credentials of the root, or <c>null</c> when it has none.</param>
    /// <returns>The root with the same kind and location.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <c>null</c>.</exception>
    public static StorageRoot From(LibraryRoot root, StorageCredentials? credentials = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        return new(root.Kind, root.Location, credentials);
    }
}
