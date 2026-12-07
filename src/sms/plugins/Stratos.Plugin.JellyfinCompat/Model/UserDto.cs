// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, the server id as text the way Jellyfin sends it, no image fields, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Dto/UserDto.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>A Stratos profile as a Jellyfin user (DECISIONS.md D-04).</summary>
/// <param name="Name">The profile's name.</param>
/// <param name="ServerId">The server's id (no dashes).</param>
/// <param name="ServerName">The server's name.</param>
/// <param name="Id">The profile's id: the Jellyfin user id.</param>
/// <param name="Configuration">Playback preferences.</param>
/// <param name="Policy">What the user may do, for the app's menus.</param>
internal sealed record UserDto(string Name, string ServerId, string ServerName, Guid Id, UserConfiguration Configuration, UserPolicy Policy)
{
    /// <summary>Gets a value indicating whether the user has a password: always, it signs in with the account's.</summary>
    public bool HasPassword { get; init; } = true;

    /// <summary>Gets a value indicating whether a password is configured.</summary>
    public bool HasConfiguredPassword { get; init; } = true;

    /// <summary>Gets a value indicating whether an easy password (Jellyfin's PIN) is configured. Never: the account password stands for it.</summary>
    public bool HasConfiguredEasyPassword { get; init; }

    /// <summary>Gets a value indicating whether the app may sign in by itself.</summary>
    public bool EnableAutoLogin { get; init; }

    /// <summary>Gets when the user last signed in, or <c>null</c>.</summary>
    public DateTimeOffset? LastLoginDate { get; init; }

    /// <summary>Gets when the user was last active, or <c>null</c>.</summary>
    public DateTimeOffset? LastActivityDate { get; init; }
}
