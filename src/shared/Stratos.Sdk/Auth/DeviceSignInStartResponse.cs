// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// The answer to <c>POST /api/v1/auth/device</c>, in the shape of RFC 8628's device authorization response: the device
/// shows <paramref name="UserCode"/> (as text and as a QR of <see cref="DeviceSignInLink"/>) and polls with
/// <paramref name="DeviceCode"/>.
/// </summary>
/// <param name="DeviceCode">
/// The secret the device polls with (<c>POST /api/v1/auth/device/token</c>). Never shown, never put into a QR code, a
/// URL or a log line.
/// </param>
/// <param name="UserCode">The code the person approves, formatted <c>XXXX-XXXX</c> (<see cref="DeviceUserCode"/>).</param>
/// <param name="ExpiresAt">When both codes stop working, in UTC.</param>
/// <param name="IntervalMs">How long the device waits between two polls, in milliseconds.</param>
/// <remarks><see cref="ToString"/> leaves the device code out, so the response can be logged safely.</remarks>
public sealed record DeviceSignInStartResponse(string DeviceCode, string UserCode, DateTimeOffset ExpiresAt, long IntervalMs)
{
    /// <summary>Returns a text form without the device code.</summary>
    /// <returns>The record's members, with the device code replaced by a placeholder.</returns>
    public override string ToString()
        => $"{nameof(DeviceSignInStartResponse)} {{ {nameof(DeviceCode)} = ***, {nameof(UserCode)} = {UserCode}, "
            + $"{nameof(ExpiresAt)} = {ExpiresAt:O}, {nameof(IntervalMs)} = {IntervalMs} }}";
}
