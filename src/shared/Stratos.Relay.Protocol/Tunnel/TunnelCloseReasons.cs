// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>The reasons of a <see cref="TunnelClose"/> (<c>TUNNEL.md</c> section 3.7).</summary>
public static class TunnelCloseReasons
{
    /// <summary>The other end closed its data connection.</summary>
    public const string Closed = "closed";

    /// <summary>No payload byte in either direction for the idle timeout, or a send stayed blocked that long.</summary>
    public const string Idle = "idle";

    /// <summary>The tunnel's lifetime ended.</summary>
    public const string Expired = "expired";

    /// <summary>A byte budget of the tunnel, the server or the relay is used up.</summary>
    public const string Quota = "quota";

    /// <summary>The relay stops.</summary>
    public const string Shutdown = "shutdown";

    /// <summary>Checks a received reason.</summary>
    /// <param name="reason">The received text.</param>
    /// <returns><c>true</c> when it is one of the reasons of this version.</returns>
    public static bool IsKnown(string? reason) => reason is Closed or Idle or Expired or Quota or Shutdown;
}
