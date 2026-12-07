// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Store;

namespace Stratos.Sdk.Apps;

/// <summary>An installed app the signed-in account may use, as the Apps section (<c>GET /api/v1/apps</c>) lists it.</summary>
/// <param name="Id">The app's identifier, unique within its store (the format of a plugin identifier).</param>
/// <param name="Name">The name shown to people.</param>
/// <param name="Version">The installed version (Semantic Versioning 2.0.0).</param>
/// <param name="Tier">How big the app is.</param>
/// <param name="Clients">The clients the app is made for; a client shows only the apps that name it.</param>
/// <param name="Store">The store the app was installed from; it is updated from that store only.</param>
public sealed record AppDto(string Id, string Name, string Version, AppTier Tier, IReadOnlyList<AppClient> Clients, PackageStoreDto Store);
