// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Net;

/// <summary>
/// Where a caller is: its network address and whether it is on the home network (NET1-04). The host works it out once
/// per request (<c>RequestOrigin</c>) and hands it to the use cases that treat remote callers more strictly, and to
/// plugins as an HTTP request feature of this type.
/// </summary>
/// <param name="Address">The caller's network address, or <c>null</c> when unknown (in-process, a Unix socket).</param>
/// <param name="IsLocalNetwork">
/// Whether the caller is on the server's own machine or the home network; <c>false</c> for a remote or unknown caller.
/// </param>
public sealed record CallerOrigin(string? Address, bool IsLocalNetwork)
{
    /// <summary>Gets the origin of a caller the host could not place: no address, and treated as remote.</summary>
    public static CallerOrigin Unknown { get; } = new(null, false);

    /// <summary>Gets the origin of a caller on the server's own machine, for background work and tests.</summary>
    public static CallerOrigin LocalMachine { get; } = new(null, true);
}
