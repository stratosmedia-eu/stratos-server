// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Playback;

namespace Stratos.Core.Streaming.Profiles;

/// <summary>
/// The device profiles the server ships for the Stratos clients (STR-02.3). A client starts from one and may adjust it
/// to the actual device before it sends it with a playback-info request. All of them are from research until the
/// device spikes (SPK-01/02) confirm them.
/// </summary>
public static class BuiltInDeviceProfiles
{
    /// <summary>Gets every built-in profile.</summary>
    public static IReadOnlyList<DeviceProfileDto> All { get; } =
        [SamsungTizenProfile.Profile, AndroidTvMedia3Profile.Profile, DesktopMpvProfile.Profile];

    /// <summary>Finds a built-in profile by its name.</summary>
    /// <param name="name">The name, such as <c>samsung-tizen</c>; any case.</param>
    /// <returns>The profile, or <c>null</c>.</returns>
    public static DeviceProfileDto? Find(string? name) =>
        All.FirstOrDefault(profile => string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase));
}
