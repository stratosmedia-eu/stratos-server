// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Core.Accounts;
using Stratos.Core.Setup;
using Stratos.MediaServer.Setup;

namespace Stratos.MediaServer.Tests.Setup;

/// <summary>Tests the test accounts a test server creates at start (<c>Stratos:TestAccounts</c>).</summary>
public sealed class TestAccountSeederTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies that on a fresh database the admin entry completes the setup and the others become household accounts,
    /// and that seeding again creates nothing twice.
    /// </summary>
    [Fact]
    public async Task SeedAsync_FreshDatabase_CreatesTheAccountsOnce()
    {
        // Arrange
        using var host = TestHost.Create(
            "--Stratos:RelaxedPasswordsForTesting=true",
            "--Stratos:TestAccounts:0:Email=joze@local.test",
            "--Stratos:TestAccounts:0:Password=test",
            "--Stratos:TestAccounts:1:Email=andrej@local.test",
            "--Stratos:TestAccounts:1:Password=test",
            "--Stratos:TestAccounts:1:ServerAdmin=true",
            "--Stratos:TestAccounts:2:Email=maja@local.test",
            "--Stratos:TestAccounts:2:Password=test",
            "--Stratos:TestAccounts:2:ProfileName=Maja");
        await using var app = host.Build();
        await StratosHost.MigrateAsync(app, Cancel);

        // Act
        await TestAccountSeeder.SeedAsync(app, Cancel);
        await TestAccountSeeder.SeedAsync(app, Cancel);

        // Assert
        var accounts = app.Services.GetRequiredService<IAccountRepository>();
        var andrej = await accounts.GetByEmailAsync("andrej@local.test", Cancel);
        var joze = await accounts.GetByEmailAsync("joze@local.test", Cancel);
        var maja = await accounts.GetByEmailAsync("maja@local.test", Cancel);
        (await app.Services.GetRequiredService<ISetupStore>().IsCompletedAsync(Cancel)).Should().BeTrue();
        andrej!.IsServerAdmin.Should().BeTrue();
        joze!.IsServerAdmin.Should().BeFalse();
        joze.IsHousehold.Should().BeTrue();
        joze.Profiles.Should().ContainSingle().Which.Name.Should().Be("joze");
        maja!.Profiles.Should().ContainSingle().Which.Name.Should().Be("Maja");
        (await accounts.CountServerAdminsAsync(Cancel)).Should().Be(1);
    }

    /// <summary>Verifies that test accounts without the relaxed test policy stop the start-up: they are for a test server only.</summary>
    [Fact]
    public void Build_TestAccountsWithoutRelaxedPasswords_Throws()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:TestAccounts:0:Email=a@local.test", "--Stratos:TestAccounts:0:Password=test");

        // Act
        var act = host.Build;

        // Assert
        act.Should().Throw<OptionsValidationException>().WithMessage("*Stratos:TestAccounts*RelaxedPasswordsForTesting*");
    }
}
