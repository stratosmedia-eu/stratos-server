// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Libraries;

/// <summary>
/// The logon of a network share, sent once in a library request. The server stores it encrypted and never returns it.
/// </summary>
/// <param name="UserName">The user name.</param>
/// <param name="Password">The password; may be empty.</param>
/// <param name="Domain">The domain or workgroup, when the share needs one.</param>
public sealed record RootLogonDto(string UserName, string Password, string? Domain = null)
{
    /// <summary>Gets a text that holds none of the values, so a log line or a failed assertion cannot leak them.</summary>
    /// <returns>A fixed text.</returns>
    public override string ToString() => "RootLogonDto { *** }";
}
