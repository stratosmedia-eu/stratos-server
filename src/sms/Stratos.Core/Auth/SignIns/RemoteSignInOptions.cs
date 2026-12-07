// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth.SignIns;

/// <summary>The <c>Stratos:Security:RemoteSignIn</c> section: who may sign in from outside the home network (NET1-04).</summary>
public sealed class RemoteSignInOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Stratos:Security:RemoteSignIn";

    /// <summary>
    /// Gets or sets whether only the accounts the server admin ticked (<see cref="Accounts.Account.AllowsRemoteSignIn"/>)
    /// may sign in, refresh their sign-in, or use a Jellyfin app token from outside the home network. Default
    /// <c>false</c>: every account may. On the home network every account may, always.
    /// </summary>
    public bool SelectedAccountsOnly { get; set; }

    /// <summary>Tells whether an account may be used by a caller.</summary>
    /// <param name="account">The account.</param>
    /// <param name="caller">Where the caller is.</param>
    /// <returns><c>true</c> when the caller is on the home network, the setting is off, or the account is ticked.</returns>
    public bool Allows(Accounts.Account account, Net.CallerOrigin caller)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(caller);

        return caller.IsLocalNetwork || !SelectedAccountsOnly || account.AllowsRemoteSignIn;
    }
}
