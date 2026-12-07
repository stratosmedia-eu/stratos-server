// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Accounts;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Accounts;

/// <summary>The owner of the server on the administration port (SSM-08.3): the lock and the transfer.</summary>
public sealed class OwnershipRoutesTests
{
    private static readonly DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies that the account the setup created is the owner and cannot be deleted, and that the owner hands the role to
    /// another server admin with their password: a wrong password and a guest as target are refused, the right one moves
    /// the role, and afterwards only the new owner can transfer it.
    /// </summary>
    [Fact]
    public async Task Owner_IsLockedAndTransfersOnlyWithPasswordToAServerAdmin()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var owner = await running.SignInAsAdminAsync(Cancel);
        using var guestResponse = await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest("guest@example.test", "Plava-Kruska-2027?", "Gost"), StratosJson.Options, Cancel);
        var guest = (await guestResponse.Content.ReadFromJsonAsync<AccountDto>(StratosJson.Options, Cancel))!;
        var next = await AddServerAdminAsync(running);

        // Act
        using var deleteOwner = await running.Client.DeleteAsync($"/api/v1/accounts/{owner.AccountId}", Cancel);
        using var toGuest = await running.Client.PostAsJsonAsync($"/api/v1/accounts/{guest.Id}/transfer-ownership", new TransferOwnershipRequest(AdminSignIn.Password), StratosJson.Options, Cancel);
        using var wrong = await running.Client.PostAsJsonAsync($"/api/v1/accounts/{next.Id}/transfer-ownership", new TransferOwnershipRequest("wrong"), StratosJson.Options, Cancel);
        using var moved = await running.Client.PostAsJsonAsync($"/api/v1/accounts/{next.Id}/transfer-ownership", new TransferOwnershipRequest(AdminSignIn.Password), StratosJson.Options, Cancel);
        var newOwner = await moved.Content.ReadFromJsonAsync<AccountDto>(StratosJson.Options, Cancel);
        var list = await running.Client.GetFromJsonAsync<PagedResult<AccountDto>>("/api/v1/accounts?page=1&pageSize=10", StratosJson.Options, Cancel);
        using var again = await running.Client.PostAsJsonAsync($"/api/v1/accounts/{owner.AccountId}/transfer-ownership", new TransferOwnershipRequest(AdminSignIn.Password), StratosJson.Options, Cancel);

        // Assert
        deleteOwner.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await deleteOwner.Content.ReadAsStringAsync(Cancel)).Should().Contain("account.ownerLocked");
        toGuest.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        wrong.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        moved.StatusCode.Should().Be(HttpStatusCode.OK);
        newOwner!.IsOwner.Should().BeTrue();
        list!.Items.Where(account => account.IsOwner).Should().ContainSingle().Which.Id.Should().Be(next.Id);
        list.Items.Single(account => account.Id == owner.AccountId).IsServerAdmin.Should().BeTrue();
        again.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private static async Task<Account> AddServerAdminAsync(RunningHost running)
    {
        await using var scope = running.App.Services.CreateAsyncScope();
        var profile = Profile.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "Ana", _now, isAccountAdmin: true).Value;
        var account = Account.Create(Guid.CreateVersion7(), "second@example.test", "not-a-real-hash", isServerAdmin: true, 2, "HR", [profile], _now).Value;
        (await scope.ServiceProvider.GetRequiredService<IAccountRepository>().AddAsync(account, Cancel)).IsSuccess.Should().BeTrue();
        return account;
    }
}
