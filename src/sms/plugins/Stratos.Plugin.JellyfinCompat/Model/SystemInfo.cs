// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record on top of the public part, no server paths (empty), Stratos' own package name, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/System/SystemInfo.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>What a signed-in Jellyfin admin may know about the server (<c>GET /System/Info</c>). Paths are never sent.</summary>
/// <param name="LocalAddress">The address clients should use to reach the server.</param>
/// <param name="ServerName">The name the admin gave the server.</param>
/// <param name="Version">The Jellyfin version the server imitates.</param>
/// <param name="ProductName">The product name clients check for.</param>
/// <param name="Id">The identifier of the server.</param>
/// <param name="WebSocketPortNumber">The port of the compatible API.</param>
internal sealed record SystemInfo(string LocalAddress, string ServerName, string Version, string ProductName, Guid Id, int WebSocketPortNumber)
{
    /// <summary>Gets a value indicating whether the first-run setup is finished: always, Stratos has its own.</summary>
    public bool StartupWizardCompleted { get; } = true;

    /// <summary>Gets the operating system, empty as in Jellyfin.</summary>
    public string OperatingSystem { get; } = string.Empty;

    /// <summary>Gets the operating system's display name, empty as in Jellyfin.</summary>
    public string OperatingSystemDisplayName { get; } = string.Empty;

    /// <summary>Gets the package name.</summary>
    public string PackageName { get; } = "stratos";

    /// <summary>Gets a value indicating whether a restart is pending.</summary>
    public bool HasPendingRestart { get; }

    /// <summary>Gets a value indicating whether the server is shutting down.</summary>
    public bool IsShuttingDown { get; }

    /// <summary>Gets a value indicating whether the server watches libraries for changes.</summary>
    public bool SupportsLibraryMonitor { get; } = true;

    /// <summary>Gets the finished installations.</summary>
    public IReadOnlyList<object> CompletedInstallations { get; } = [];

    /// <summary>Gets a value indicating whether the server can restart itself.</summary>
    public bool CanSelfRestart { get; }

    /// <summary>Gets a value indicating whether the server can open a browser.</summary>
    public bool CanLaunchWebBrowser { get; }

    /// <summary>Gets the data path; never sent.</summary>
    public string ProgramDataPath { get; } = string.Empty;

    /// <summary>Gets the web client path; Stratos serves no Jellyfin web client.</summary>
    public string WebPath { get; } = string.Empty;

    /// <summary>Gets the items-by-name path; never sent.</summary>
    public string ItemsByNamePath { get; } = string.Empty;

    /// <summary>Gets the cache path; never sent.</summary>
    public string CachePath { get; } = string.Empty;

    /// <summary>Gets the log path; never sent.</summary>
    public string LogPath { get; } = string.Empty;

    /// <summary>Gets the metadata path; never sent.</summary>
    public string InternalMetadataPath { get; } = string.Empty;

    /// <summary>Gets the transcoding path; never sent.</summary>
    public string TranscodingTempPath { get; } = string.Empty;

    /// <summary>Gets the cast receiver applications.</summary>
    public IReadOnlyList<object> CastReceiverApplications { get; } = [];

    /// <summary>Gets a value indicating whether an update is available.</summary>
    public bool HasUpdateAvailable { get; }

    /// <summary>Gets where the encoder comes from, as Jellyfin's enum name.</summary>
    public string EncoderLocation { get; } = "System";

    /// <summary>Gets the system architecture, as Jellyfin's enum name.</summary>
    public string SystemArchitecture { get; } = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString();
}
