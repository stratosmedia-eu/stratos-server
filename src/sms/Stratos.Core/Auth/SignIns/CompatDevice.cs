// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text;

namespace Stratos.Core.Auth.SignIns;

/// <summary>What a Jellyfin app says about itself in its <c>Authorization: MediaBrowser …</c> header.</summary>
/// <param name="DeviceId">The app's device identifier, any text (Jellyfin does not prescribe a form).</param>
/// <param name="Name">The device's name.</param>
/// <param name="Client">The app's name.</param>
/// <param name="ClientVersion">The app's version.</param>
public sealed record CompatDevice(string? DeviceId, string? Name, string? Client, string? ClientVersion)
{
    /// <summary>
    /// Turns the app's device text into a Stratos Device ID: the same text always gives the same ID, so the app's later
    /// sign-ins land on the same device record.
    /// </summary>
    /// <returns>A stable identifier; <see cref="Guid.Empty"/> when the app sent none.</returns>
    public Guid ToDeviceGuid()
    {
        if (string.IsNullOrWhiteSpace(DeviceId))
        {
            return Guid.Empty;
        }

        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes("jellyfin-device:" + DeviceId), hash);
        return new Guid(hash[..16]);
    }
}
