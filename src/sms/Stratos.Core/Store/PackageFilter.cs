// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;
using Stratos.Sdk.Store;

namespace Stratos.Core.Store;

/// <summary>The filters of a tab of Orbit (D-05); each applies inside one tab, never across tabs. Absent means any.</summary>
/// <param name="Kind">Plugins or apps.</param>
/// <param name="MediaType">The media type a package is about.</param>
/// <param name="Category">The store's category.</param>
/// <param name="Installed">Only installed packages (<c>true</c>) or only the others (<c>false</c>).</param>
/// <param name="HasUpdate">Only packages with an update from their own store (<c>true</c>) or only the others.</param>
public sealed record PackageFilter(PackageKind? Kind = null, MediaType? MediaType = null, string? Category = null, bool? Installed = null, bool? HasUpdate = null)
{
    /// <summary>Gets the filter that keeps everything.</summary>
    public static PackageFilter None { get; } = new();

    /// <summary>Tells whether a listing passes the filter.</summary>
    /// <param name="listing">The listing.</param>
    /// <returns><c>true</c> when it passes every set filter.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="listing"/> is <c>null</c>.</exception>
    public bool Matches(PackageListingDto listing)
    {
        ArgumentNullException.ThrowIfNull(listing);
        return (Kind is null || listing.Kind == Kind)
            && (MediaType is null || listing.MediaType == MediaType)
            && (Category is null || string.Equals(listing.Category, Category, StringComparison.Ordinal))
            && (Installed is null || (listing.InstalledVersion is not null) == Installed)
            && (HasUpdate is null || listing.HasUpdate == HasUpdate);
    }
}
