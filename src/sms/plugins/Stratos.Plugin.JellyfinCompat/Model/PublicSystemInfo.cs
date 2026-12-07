// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, nullable annotations, the identifier typed as Guid, 2026-10-11.
// Derived from: jellyfin/MediaBrowser.Model/System/PublicSystemInfo.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>What a Jellyfin client may know about the server before it signs in.</summary>
/// <param name="LocalAddress">The address clients should use to reach the server.</param>
/// <param name="ServerName">The name the admin gave the server.</param>
/// <param name="Version">The Jellyfin version the server imitates (<see cref="JellyfinTarget.Version"/>).</param>
/// <param name="ProductName">The product name clients check for.</param>
/// <param name="Id">The identifier of the server.</param>
/// <param name="StartupWizardCompleted">Whether first-run setup is finished; clients send the user to the wizard otherwise.</param>
internal sealed record PublicSystemInfo(
    string LocalAddress,
    string ServerName,
    string Version,
    string ProductName,
    Guid Id,
    bool StartupWizardCompleted)
{
    /// <summary>Gets the operating system. Jellyfin no longer sets it and sends an empty string; clients still expect the property.</summary>
    public string OperatingSystem { get; } = string.Empty;
}
