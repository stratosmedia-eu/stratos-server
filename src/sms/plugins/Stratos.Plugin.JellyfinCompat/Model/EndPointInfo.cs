// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Net/EndPointInfo.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>Where a request comes from, as far as the connection says.</summary>
/// <param name="IsLocal">Whether the request comes from the server's own machine.</param>
/// <param name="IsInNetwork">Whether the request comes from a local network.</param>
internal sealed record EndPointInfo(bool IsLocal, bool IsInNetwork);
