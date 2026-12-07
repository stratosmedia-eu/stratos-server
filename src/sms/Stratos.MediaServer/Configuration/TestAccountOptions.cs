// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Configuration;

/// <summary>
/// One account a test server creates at start when it is missing (<c>Stratos:TestAccounts:&lt;n&gt;</c>), so that a
/// test database that is deleted and created again keeps its test accounts. Never for a real server.
/// </summary>
/// <remarks><see cref="ToString"/> leaves the password out, so the options can be logged safely.</remarks>
public sealed class TestAccountOptions
{
    /// <summary>Gets or sets the e-mail address the account signs in with.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>Gets or sets the password. It only has to pass the relaxed test policy (4 characters or more).</summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the first profile; the part of the e-mail address before the <c>@</c> when empty.</summary>
    public string? ProfileName { get; set; }

    /// <summary>
    /// Gets or sets whether the account manages the server. Such an account completes the first-run setup when the
    /// server has none yet; on a server that is set up already it is created as a household account instead.
    /// </summary>
    public bool ServerAdmin { get; set; }

    /// <summary>Returns a text form without the password.</summary>
    /// <returns>The e-mail address and whether the account manages the server.</returns>
    public override string ToString() => $"{Email}{(ServerAdmin ? " (server admin)" : string.Empty)}";
}
