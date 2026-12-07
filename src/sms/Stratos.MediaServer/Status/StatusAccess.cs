// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.Status;

/// <summary>What a caller may see of the status (D-30).</summary>
internal enum StatusLevel
{
    /// <summary>Nothing: the endpoint answers 404, as if it did not exist.</summary>
    Hidden,

    /// <summary>Counts only: no names, no titles.</summary>
    Counts,

    /// <summary>Counts and details.</summary>
    Full,
}

/// <summary>Decides the <see cref="StatusLevel"/> of a caller (D-30): the one place that holds the rule.</summary>
internal static class StatusAccess
{
    /// <summary>Decides.</summary>
    /// <param name="isServerAdmin">Whether the caller is signed in as a server admin.</param>
    /// <param name="isLocalNetwork">Whether the request comes from the home network.</param>
    /// <param name="options">The switches.</param>
    /// <returns>Admins see everything on the home network, and from outside only when remote access is on; anyone else sees counts on the home network when that switch is on; everything else is hidden.</returns>
    public static StatusLevel Decide(bool isServerAdmin, bool isLocalNetwork, StatusOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (isServerAdmin)
        {
            return isLocalNetwork || options.RemoteAccessEnabled ? StatusLevel.Full : StatusLevel.Hidden;
        }

        return isLocalNetwork && options.HomeNetworkCountsEnabled ? StatusLevel.Counts : StatusLevel.Hidden;
    }
}
