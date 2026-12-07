// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Store;

/// <summary>One version of one package in a store's catalog index (ORB-01).</summary>
/// <param name="Id">The package's identifier.</param>
/// <param name="Kind">Plugin or app.</param>
/// <param name="Name">The name shown to people.</param>
/// <param name="Version">The version, Semantic Versioning 2.0.0.</param>
/// <param name="MinServerVersion">The oldest server version it works with.</param>
/// <param name="Url">Where the package's archive is: relative to the index, or an absolute https URL.</param>
/// <param name="Size">The archive's size in bytes.</param>
/// <param name="Sha256">The SHA-256 of the archive, 64 lowercase hexadecimal digits. The signature covers it.</param>
/// <param name="MediaType">The media type a plugin or app is about, for the store's filter; absent for one about none.</param>
/// <param name="Category">The store's category, a lowercase key (<c>metadata</c>, <c>subtitles</c>, <c>games</c>); absent for none.</param>
public sealed record CatalogEntryDto(
    string Id,
    PackageKind Kind,
    string Name,
    string Version,
    string MinServerVersion,
    string Url,
    long Size,
    string Sha256,
    MediaType? MediaType = null,
    string? Category = null);
