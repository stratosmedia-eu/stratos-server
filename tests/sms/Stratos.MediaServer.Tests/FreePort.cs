// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;

namespace Stratos.MediaServer.Tests;

/// <summary>Finds a loopback port that is free right now, for a host that needs a second port it knows in advance.</summary>
internal static class FreePort
{
    /// <summary>Gets a free loopback port.</summary>
    /// <returns>The port number.</returns>
    public static int Get()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
