// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record with the upstream defaults, enums as text, Stratos' own provider names, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Users/UserPolicy.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>
/// What a Jellyfin user may do, as Jellyfin apps read it. Stratos enforces its own rules on the server (D-13); this only
/// tells the app which menus to show. Jellyfin's defaults, except where Stratos says otherwise.
/// </summary>
internal sealed record UserPolicy
{
    /// <summary>Gets a value indicating whether the user is an administrator (a Stratos server admin).</summary>
    public bool IsAdministrator { get; init; }

    /// <summary>Gets a value indicating whether the user is hidden from the login screen. Always: Stratos never lists profiles to strangers.</summary>
    public bool IsHidden { get; init; } = true;

    /// <summary>Gets a value indicating whether the user manages collections.</summary>
    public bool EnableCollectionManagement { get; init; }

    /// <summary>Gets a value indicating whether the user manages subtitles.</summary>
    public bool EnableSubtitleManagement { get; init; }

    /// <summary>Gets a value indicating whether the user manages lyrics.</summary>
    public bool EnableLyricManagement { get; init; }

    /// <summary>Gets a value indicating whether the user is disabled.</summary>
    public bool IsDisabled { get; init; }

    /// <summary>Gets the highest parental rating, or <c>null</c>.</summary>
    public int? MaxParentalRating { get; init; }

    /// <summary>Gets the blocked tags.</summary>
    public IReadOnlyList<string> BlockedTags { get; init; } = [];

    /// <summary>Gets the allowed tags.</summary>
    public IReadOnlyList<string> AllowedTags { get; init; } = [];

    /// <summary>Gets a value indicating whether the user may change preferences.</summary>
    public bool EnableUserPreferenceAccess { get; init; } = true;

    /// <summary>Gets the access schedules.</summary>
    public IReadOnlyList<object> AccessSchedules { get; init; } = [];

    /// <summary>Gets the kinds of unrated items that are blocked.</summary>
    public IReadOnlyList<string> BlockUnratedItems { get; init; } = [];

    /// <summary>Gets a value indicating whether the user controls other users' sessions.</summary>
    public bool EnableRemoteControlOfOtherUsers { get; init; }

    /// <summary>Gets a value indicating whether shared devices may be controlled.</summary>
    public bool EnableSharedDeviceControl { get; init; } = true;

    /// <summary>Gets a value indicating whether remote access is allowed.</summary>
    public bool EnableRemoteAccess { get; init; } = true;

    /// <summary>Gets a value indicating whether the user manages live TV.</summary>
    public bool EnableLiveTvManagement { get; init; }

    /// <summary>Gets a value indicating whether the user watches live TV.</summary>
    public bool EnableLiveTvAccess { get; init; }

    /// <summary>Gets a value indicating whether the user plays media.</summary>
    public bool EnableMediaPlayback { get; init; } = true;

    /// <summary>Gets a value indicating whether audio may be transcoded.</summary>
    public bool EnableAudioPlaybackTranscoding { get; init; } = true;

    /// <summary>Gets a value indicating whether video may be transcoded.</summary>
    public bool EnableVideoPlaybackTranscoding { get; init; } = true;

    /// <summary>Gets a value indicating whether remuxing is allowed.</summary>
    public bool EnablePlaybackRemuxing { get; init; } = true;

    /// <summary>Gets a value indicating whether remote sources are always transcoded.</summary>
    public bool ForceRemoteSourceTranscoding { get; init; }

    /// <summary>Gets a value indicating whether the user may delete content. Never through this API.</summary>
    public bool EnableContentDeletion { get; init; }

    /// <summary>Gets the folders the user may delete from.</summary>
    public IReadOnlyList<string> EnableContentDeletionFromFolders { get; init; } = [];

    /// <summary>Gets a value indicating whether the user may download.</summary>
    public bool EnableContentDownloading { get; init; } = true;

    /// <summary>Gets a value indicating whether sync transcoding is allowed.</summary>
    public bool EnableSyncTranscoding { get; init; } = true;

    /// <summary>Gets a value indicating whether media conversion is allowed.</summary>
    public bool EnableMediaConversion { get; init; } = true;

    /// <summary>Gets the enabled devices.</summary>
    public IReadOnlyList<string> EnabledDevices { get; init; } = [];

    /// <summary>Gets a value indicating whether every device is enabled.</summary>
    public bool EnableAllDevices { get; init; } = true;

    /// <summary>Gets the enabled channels.</summary>
    public IReadOnlyList<Guid> EnabledChannels { get; init; } = [];

    /// <summary>Gets a value indicating whether every channel is enabled.</summary>
    public bool EnableAllChannels { get; init; } = true;

    /// <summary>Gets the enabled folders.</summary>
    public IReadOnlyList<Guid> EnabledFolders { get; init; } = [];

    /// <summary>Gets a value indicating whether every folder is enabled. The server filters anyway (D-13).</summary>
    public bool EnableAllFolders { get; init; } = true;

    /// <summary>Gets the number of failed logins. Stratos throttles instead of counting toward a lockout.</summary>
    public int InvalidLoginAttemptCount { get; init; }

    /// <summary>Gets the failed logins before a lockout; -1 for none, as Stratos never locks out.</summary>
    public int LoginAttemptsBeforeLockout { get; init; } = -1;

    /// <summary>Gets the most sessions; 0 for no limit (stream limits are Stratos' own, D-16).</summary>
    public int MaxActiveSessions { get; init; }

    /// <summary>Gets a value indicating whether public sharing is allowed.</summary>
    public bool EnablePublicSharing { get; init; }

    /// <summary>Gets the blocked media folders.</summary>
    public IReadOnlyList<Guid> BlockedMediaFolders { get; init; } = [];

    /// <summary>Gets the blocked channels.</summary>
    public IReadOnlyList<Guid> BlockedChannels { get; init; } = [];

    /// <summary>Gets the bitrate limit for remote clients; 0 for none.</summary>
    public int RemoteClientBitrateLimit { get; init; }

    /// <summary>Gets the authentication provider's name. Apps require the field; the value is Stratos' own.</summary>
    public string AuthenticationProviderId { get; init; } = "Stratos.Authentication";

    /// <summary>Gets the password reset provider's name. Apps require the field; the value is Stratos' own.</summary>
    public string PasswordResetProviderId { get; init; } = "Stratos.PasswordReset";

    /// <summary>Gets the SyncPlay access, as Jellyfin's enum name. Stratos has no SyncPlay.</summary>
    public string SyncPlayAccess { get; init; } = "None";
}
