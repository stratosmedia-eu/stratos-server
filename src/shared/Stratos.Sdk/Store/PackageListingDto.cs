// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Store;

/// <summary>One package of a store as a tab of Orbit lists it: the newest version the server can use (ORB-03).</summary>
/// <param name="Id">The package's identifier within its store.</param>
/// <param name="Kind">Plugin or app.</param>
/// <param name="Name">The name shown to people.</param>
/// <param name="Version">The newest version in the store that works with this server.</param>
/// <param name="MediaType">The media type it is about; absent for one about none.</param>
/// <param name="Category">The store's category; absent for none.</param>
/// <param name="InstalledVersion">The installed version, when it is installed <b>from this store</b>; else absent.</param>
/// <param name="HasUpdate">
/// <c>true</c> when it is installed from this store and the store has a newer version. A package with the same
/// identifier in another store is a different package, never an update (D-05).
/// </param>
public sealed record PackageListingDto(
    string Id,
    PackageKind Kind,
    string Name,
    string Version,
    MediaType? MediaType = null,
    string? Category = null,
    string? InstalledVersion = null,
    bool HasUpdate = false);
