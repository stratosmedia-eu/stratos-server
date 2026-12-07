// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;

namespace Stratos.Storage.Smb;

/// <summary>
/// What tells one pool of connections from another: the server, the share, and who logs on. Two roots on
/// one share with the same credentials use the same connections.
/// </summary>
/// <param name="Host">The host name or IP address, lower-case.</param>
/// <param name="Port">The TCP port.</param>
/// <param name="Share">The name of the share, lower-case.</param>
/// <param name="Credentials">The credentials, or <c>null</c> for guest access.</param>
internal sealed record SmbShareKey(string Host, int Port, string Share, StorageCredentials? Credentials)
{
    /// <summary>Creates the key for a location.</summary>
    /// <param name="location">The location of the root.</param>
    /// <param name="credentials">The credentials of the root, or <c>null</c>.</param>
    /// <returns>The key.</returns>
    public static SmbShareKey For(SmbLocation location, StorageCredentials? credentials) =>
        new(location.Host.ToLowerInvariant(), location.Port, location.Share.ToLowerInvariant(), credentials);
}
