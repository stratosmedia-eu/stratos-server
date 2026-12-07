// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Store;

/// <summary>The errors of Orbit, the store. Codes start with <c>store.</c>.</summary>
/// <remarks>The messages never repeat what a store sent: that text belongs to a third party and goes to the log.</remarks>
public static class StoreErrors
{
    /// <summary>Gets the error for a catalog no trusted key signed, or that was changed after signing.</summary>
    public static Error CatalogSignatureInvalid { get; } = Error.Unprocessable(
        "store.catalogSignatureInvalid",
        "The store's catalog is not signed by a key this server trusts, or it was changed after signing.");

    /// <summary>Gets the error for a signed catalog whose content breaks the format.</summary>
    public static Error CatalogInvalid { get; } = Error.Unprocessable(
        "store.catalogInvalid",
        "The store's catalog is not in the Orbit format.");

    /// <summary>Gets the error for a catalog past its expiry, or dated in the future.</summary>
    public static Error CatalogExpired { get; } = Error.Unprocessable(
        "store.catalogExpired",
        "The store's catalog has expired or is dated in the future. The store has to publish a fresh one.");

    /// <summary>Gets the error for a package whose bytes do not match what the catalog or its manifest says.</summary>
    public static Error PackageTampered { get; } = Error.Unprocessable(
        "store.packageTampered",
        "The package does not match its catalog entry or its manifest. It was not installed.");

    /// <summary>Gets the error for a package that breaks the format (no manifest, an unsafe path, too large).</summary>
    public static Error PackageInvalid { get; } = Error.Unprocessable(
        "store.packageInvalid",
        "The package is not in the Orbit format. It was not installed.");

    /// <summary>Gets the error for adding a third-party store without accepting the warning (D-05).</summary>
    public static Error WarningNotAccepted { get; } = Error.Validation(
        "store.warningNotAccepted",
        "A third-party store is unofficial and not reviewed by Stratos. Accept this warning to add it.");

    /// <summary>Gets the error for a store URL that is not an https URL without user name or password.</summary>
    public static Error UrlInvalid { get; } = Error.Validation(
        "store.urlInvalid",
        "A store's address is an https URL without a user name or password.");

    /// <summary>Gets the error for a store name that is empty, too long, or holds control characters.</summary>
    public static Error NameInvalid { get; } = Error.Validation(
        "store.nameInvalid",
        "A store's name has 1 to 100 characters.");

    /// <summary>Gets the error for a store URL that is already added.</summary>
    public static Error UrlTaken { get; } = Error.Conflict(
        "store.urlTaken",
        "A store with this address is already added.");

    /// <summary>Gets the error for a third-party store that does not exist.</summary>
    public static Error StoreNotFound { get; } = Error.NotFound(
        "store.notFound",
        "There is no third-party store with this identifier.");

    /// <summary>Gets the error for removing a store something is still installed from.</summary>
    public static Error StoreInUse { get; } = Error.Conflict(
        "store.inUse",
        "Something installed from this store is still installed. Remove it first.");

    /// <summary>Gets the error for a store whose catalog could not be fetched.</summary>
    public static Error StoreUnreachable { get; } = Error.Unexpected(
        "store.unreachable",
        "The store's catalog could not be fetched.");
}
