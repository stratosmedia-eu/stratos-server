// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Libraries;

/// <summary>
/// One storage location of a library: a provider kind plus a location (DECISIONS.md D-11). Part of
/// the <see cref="Library"/> aggregate.
/// </summary>
/// <remarks>
/// <para>
/// A root has its own identifier because items refer to it: <see cref="Items.MediaItem.Path"/> is
/// relative to <see cref="Items.MediaItem.RootId"/>. Moving a root (a new mount point, a renamed
/// share) therefore changes one location and no item.
/// </para>
/// <para>
/// The location is kept in the normal form of <see cref="RootLocation"/> (LIB-02.1), so two spellings of one
/// place are one root. The checks here are about form only: whether the location exists is the storage
/// provider's question, and whether roots of a library overlap is <see cref="Library.Create"/>'s.
/// </para>
/// </remarks>
public sealed record LibraryRoot
{
    /// <summary>The largest number of characters in a location.</summary>
    public const int MaxLocationLength = 2048;

    private LibraryRoot(Guid id, StorageKind kind, string location)
    {
        Id = id;
        Kind = kind;
        Location = location;
    }

    /// <summary>Gets the identifier of the root.</summary>
    public Guid Id { get; }

    /// <summary>Gets the kind of storage provider that reads the root.</summary>
    public StorageKind Kind { get; }

    /// <summary>
    /// Gets the location in the form of its kind: an absolute path for <see cref="StorageKind.Local"/>,
    /// an <c>smb://host/share/path</c> URL without credentials for <see cref="StorageKind.Smb"/>.
    /// </summary>
    public string Location { get; }

    /// <summary>
    /// Gets the reference of the root's stored logon (<c>IStorageCredentialStore</c>), or <c>null</c> when the root needs none.
    /// It is an opaque name; the credentials themselves are never part of a root.
    /// </summary>
    public string? CredentialsRef { get; init; }

    /// <summary>Creates a root, for a new library or from stored data.</summary>
    /// <param name="id">The identifier of the root.</param>
    /// <param name="kind">The kind of storage provider that reads the root.</param>
    /// <param name="location">The location, in the form of <paramref name="kind"/>. Surrounding white space is removed.</param>
    /// <returns>
    /// The root, or <see cref="LibraryErrors.RootLocationInvalid"/> or
    /// <see cref="LibraryErrors.RootLocationHasCredentials"/>.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is the empty GUID.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="kind"/> is not a defined value.</exception>
    public static Result<LibraryRoot> Create(Guid id, StorageKind kind, string? location)
    {
        DomainRules.RequireId(id, nameof(id));
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown storage kind.");
        }

        var text = DomainRules.NormalizeText(location, MaxLocationLength);
        if (text is null)
        {
            return LibraryErrors.RootLocationInvalid(kind);
        }

        if (kind == StorageKind.Smb && HasUserInfo(text))
        {
            return LibraryErrors.RootLocationHasCredentials;
        }

        var normal = RootLocation.Normalize(kind, text);
        return normal is null || normal.Length > MaxLocationLength
            ? LibraryErrors.RootLocationInvalid(kind)
            : new LibraryRoot(id, kind, normal);
    }

    private static bool HasUserInfo(string location) =>
        Uri.TryCreate(location, UriKind.Absolute, out var uri) && uri.UserInfo.Length > 0;
}
