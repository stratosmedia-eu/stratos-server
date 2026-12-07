// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: the fields the sign-in answer needs only, as an immutable record, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Dto/SessionInfoDto.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>A Stratos sign-in as a Jellyfin session, in the answer to a sign-in.</summary>
/// <param name="Id">The sign-in's id (no dashes).</param>
/// <param name="UserId">The profile's id.</param>
/// <param name="UserName">The profile's name.</param>
/// <param name="Client">The app's name.</param>
/// <param name="DeviceId">The app's device id, as it sent it.</param>
/// <param name="DeviceName">The device's name.</param>
/// <param name="ApplicationVersion">The app's version.</param>
/// <param name="ServerId">The server's id (no dashes).</param>
/// <param name="LastActivityDate">When the sign-in was last used.</param>
internal sealed record SessionInfoDto(
    string Id,
    Guid UserId,
    string UserName,
    string Client,
    string DeviceId,
    string DeviceName,
    string ApplicationVersion,
    string ServerId,
    DateTimeOffset LastActivityDate)
{
    /// <summary>Gets a value indicating whether the session is active.</summary>
    public bool IsActive { get; init; } = true;

    /// <summary>Gets a value indicating whether the session accepts media control. Not through this API (REMOTE, D-20).</summary>
    public bool SupportsMediaControl { get; init; }

    /// <summary>Gets a value indicating whether the session accepts remote control.</summary>
    public bool SupportsRemoteControl { get; init; }

    /// <summary>Gets a value indicating whether the device has a name of its own.</summary>
    public bool HasCustomDeviceName { get; init; }

    /// <summary>Gets the media types the session plays.</summary>
    public IReadOnlyList<string> PlayableMediaTypes { get; init; } = [];

    /// <summary>Gets the commands the session supports.</summary>
    public IReadOnlyList<string> SupportedCommands { get; init; } = [];
}
