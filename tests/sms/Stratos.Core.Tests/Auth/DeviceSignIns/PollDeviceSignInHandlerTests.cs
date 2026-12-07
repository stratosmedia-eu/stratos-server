// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Accounts;
using Stratos.Core.Auth.DeviceSignIns;
using Stratos.Core.Auth.DeviceSignIns.Commands;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Ids;
using Stratos.Core.Net;
using Stratos.Core.Tests.Plugins;

namespace Stratos.Core.Tests.Auth.DeviceSignIns;

/// <summary>
/// Tests the poll's remote sign-in check (AUTH-07 review): the tokens go to whoever polls, so an account that may sign in
/// only at home gets no tokens for a poll from outside, even when the request was started at home.
/// </summary>
public sealed class PollDeviceSignInHandlerTests
{
    private static readonly CallerOrigin _home = new("192.0.2.10", true);
    private static readonly CallerOrigin _outside = new("203.0.113.7", false);

    /// <summary>Verifies that a home-only account's approved request gives no tokens to a poll from outside the home network.</summary>
    [Fact]
    public async Task HandleAsync_HomeOnlyAccountPolledFromOutside_IsRefused()
    {
        // Arrange
        var (handler, code, store) = Approved();

        // Act
        var result = await handler.HandleAsync(code, _outside, TestContext.Current.CancellationToken);

        // Assert
        result.Error.Should().Be(DeviceSignInErrors.RemoteSignInNotAllowed);
        await store.DidNotReceive().AddAsync(Arg.Any<SignIn>(), Arg.Any<RefreshToken>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that the same account's poll from the home network gets its sign-in.</summary>
    [Fact]
    public async Task HandleAsync_HomeOnlyAccountPolledAtHome_SignsIn()
    {
        // Arrange
        var (handler, code, store) = Approved();

        // Act
        var result = await handler.HandleAsync(code, _home, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await store.Received(1).AddAsync(Arg.Any<SignIn>(), Arg.Any<RefreshToken>(), Arg.Any<CancellationToken>());
    }

    private static (PollDeviceSignInHandler Handler, string DeviceCode, ISignInStore Store) Approved()
    {
        var clock = new ManualTimeProvider(Samples.Now);
        var account = Account.Create(Samples.NewId(), "ana@example.com", "hash", false, 2, null, [Samples.Profile()], Samples.Now).Value
            .WithRemoteSignIn(false, Samples.Now);
        var accounts = Substitute.For<IAccountRepository>();
        accounts.GetByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(account);
        var store = Substitute.For<ISignInStore>();
        var ids = Substitute.For<IIdGenerator>();
        ids.NewId().Returns(_ => Guid.CreateVersion7());
        var requests = new DeviceSignInRequests(clock);
        var started = requests.Start(Guid.CreateVersion7(), "Living room TV", "SMP", "1.0", _home).Value;
        requests.Approve(started.UserCode, account.Id).Should().BeTrue();
        clock.Advance(TimeSpan.FromSeconds(5));
        var handler = new PollDeviceSignInHandler(requests, accounts, store, new RemoteSignInOptions { SelectedAccountsOnly = true }, ids, clock);
        return (handler, started.DeviceCode, store);
    }
}
