// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth.DeviceSignIns;

/// <summary>A new device sign-in request, as the device gets it (AUTH-07).</summary>
/// <param name="DeviceCode">The secret the device polls with. Never logged.</param>
/// <param name="UserCode">The code the device shows, normalized (eight letters, no dash).</param>
/// <param name="ExpiresAt">When the request stops working, in UTC.</param>
/// <param name="Interval">How long the device waits between two polls.</param>
public sealed record DeviceSignInStart(string DeviceCode, string UserCode, DateTimeOffset ExpiresAt, TimeSpan Interval)
{
    /// <summary>Returns a text form without the device code.</summary>
    /// <returns>The record's members, with the device code replaced by a placeholder.</returns>
    public override string ToString() =>
        $"{nameof(DeviceSignInStart)} {{ {nameof(DeviceCode)} = ***, {nameof(UserCode)} = {UserCode}, {nameof(ExpiresAt)} = {ExpiresAt:O}, {nameof(Interval)} = {Interval} }}";
}
