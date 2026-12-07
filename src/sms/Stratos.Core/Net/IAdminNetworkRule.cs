// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Net;

/// <summary>
/// The administration port's rule for where a caller is (D-37): the home network, without the CGNAT VPN ranges unless the
/// admin trusts them. Used by what shows server-administration data outside the administration port (the Jellyfin-compatible
/// API, the realtime hub's admin events): a server admin calling from elsewhere gets what any other profile gets (ADMNET-01g).
/// </summary>
public interface IAdminNetworkRule
{
    /// <summary>Tells whether a caller is where server administration is allowed without the remote-admin locks.</summary>
    /// <param name="caller">The caller, after the trusted proxies.</param>
    /// <returns><c>true</c> for a caller on the home network as the administration port counts it.</returns>
    bool IsAdminNetwork(CallerOrigin caller);
}
