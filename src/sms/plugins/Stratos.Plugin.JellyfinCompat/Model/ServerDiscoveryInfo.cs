// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, 2026-10-11.
// Derived from: jellyfin/MediaBrowser.Model/ApiClient/ServerDiscoveryInfo.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>The answer to a discovery broadcast.</summary>
/// <param name="Address">The address clients should use to reach the server.</param>
/// <param name="Id">The identifier of the server, 32 hexadecimal digits.</param>
/// <param name="Name">The name the admin gave the server.</param>
/// <param name="EndpointAddress">An address the server suggests for the asking client's network, if any.</param>
internal sealed record ServerDiscoveryInfo(string Address, string Id, string Name, string? EndpointAddress = null);
