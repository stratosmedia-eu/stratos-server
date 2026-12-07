// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Net;

namespace Stratos.Core.Tests.Auth;

/// <summary>Tests the rule for remote sign-in limited to selected accounts (NET1-04).</summary>
public sealed class RemoteSignInOptionsTests
{
    /// <summary>Verifies the rule: at home always; from outside when the setting is off or the account is ticked.</summary>
    /// <param name="selectedOnly">Whether remote sign-in is limited to selected accounts.</param>
    /// <param name="ticked">Whether the account is ticked.</param>
    /// <param name="atHome">Whether the caller is on the home network.</param>
    /// <param name="expected">Whether the account may be used.</param>
    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(true, false, true, true)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, false, true)]
    public void Allows_EachCombination_FollowsTheRule(bool selectedOnly, bool ticked, bool atHome, bool expected)
    {
        // Arrange
        var options = new RemoteSignInOptions { SelectedAccountsOnly = selectedOnly };
        var account = Account.Create(Samples.NewId(), "ana@example.com", "hash", false, 2, null, [Samples.Profile()], Samples.Now).Value
            .WithRemoteSignIn(ticked, Samples.Now);

        // Act
        var allowed = options.Allows(account, new CallerOrigin("203.0.113.7", atHome));

        // Assert
        allowed.Should().Be(expected);
        account.AllowsRemoteSignIn.Should().Be(ticked);
    }

    /// <summary>Verifies that an unknown caller counts as remote.</summary>
    [Fact]
    public void Unknown_CallerOrigin_IsNotOnTheHomeNetwork()
    {
        // Act & Assert
        CallerOrigin.Unknown.IsLocalNetwork.Should().BeFalse();
        CallerOrigin.LocalMachine.IsLocalNetwork.Should().BeTrue();
    }
}
