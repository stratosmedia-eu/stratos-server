// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>Why a session ended (<see cref="SessionClose.Reason"/>). A reason never changes its meaning.</summary>
public static class SessionCloseReasons
{
    /// <summary>A peer ended the session (hole punching worked, failed, or the server declined).</summary>
    public const string Closed = "closed";

    /// <summary>The session's lifetime (<see cref="RelayProtocol.SessionLifetimeMs"/>) ended.</summary>
    public const string Expired = "expired";

    /// <summary>The other peer's connection to the relay ended.</summary>
    public const string Gone = "gone";

    /// <summary>Checks a received reason.</summary>
    /// <param name="reason">The received text.</param>
    /// <returns><c>true</c> when the reason is one of this version's.</returns>
    public static bool IsKnown(string? reason) => reason is Closed or Expired or Gone;
}
