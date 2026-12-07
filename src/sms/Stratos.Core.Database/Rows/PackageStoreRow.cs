// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using Stratos.Core.Store;

namespace Stratos.Core.Database.Rows;

/// <summary>A third-party row of <c>package_stores</c> (ORB-03). See <see cref="LibraryRow"/> for why rows are shared.</summary>
public sealed class PackageStoreRow
{
    /// <summary>Gets or sets the identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public required string Name { get; set; }

    /// <summary>Gets or sets the catalog's URL.</summary>
    public required string Url { get; set; }

    /// <summary>Gets or sets when it was added.</summary>
    public DateTimeOffset AddedAt { get; set; }

    /// <summary>Gets or sets the trusted keys: raw public keys, base64url, comma-separated.</summary>
    public required string PublicKeys { get; set; }

    /// <summary>Makes the row of a store.</summary>
    /// <param name="store">The store.</param>
    /// <returns>The row.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="store"/> is <c>null</c>.</exception>
    public static PackageStoreRow From(ThirdPartyStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        return new PackageStoreRow
        {
            Id = store.Id,
            Name = store.Name,
            Url = store.Url.AbsoluteUri,
            AddedAt = store.AddedAt,
            PublicKeys = string.Join(',', store.Keys.Select(key => Base64Url.EncodeToString([.. key.PublicKey]))),
        };
    }

    /// <summary>Turns the row into the store.</summary>
    /// <returns>The store.</returns>
    /// <exception cref="FormatException">Thrown when the stored keys or URL are not valid: the server wrote them, so it is a bug.</exception>
    public ThirdPartyStore ToEntity() => new(
        Id,
        Name,
        StoreUrls.Parse(Url) ?? throw new FormatException("The stored store URL is not valid."),
        AddedAt,
        [.. PublicKeys.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(key => new CatalogKey(Base64Url.DecodeFromChars(key)))]);
}
