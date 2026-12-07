// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Setup;
using Stratos.Core.Setup.Commands;
using Stratos.MediaServer.Configuration;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Setup;

/// <summary>
/// Creates the test accounts of <see cref="StratosOptions.TestAccounts"/> that are missing, at every start of a test
/// server, so that a test database that is deleted and created again keeps its test accounts. Existing accounts are never
/// changed, not even their passwords.
/// </summary>
internal static partial class TestAccountSeeder
{
    // The regional settings a seeded setup gets; the admin changes them later like any others.
    private const string SeedTimeZone = "UTC";
    private const string SeedLanguage = "hr";

    /// <summary>Creates the missing test accounts. Call it after the migrations.</summary>
    /// <param name="app">The built and migrated host.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when every configured account exists.</returns>
    public static async Task SeedAsync(WebApplication app, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(app);

        var options = app.Services.GetRequiredService<IOptions<StratosOptions>>().Value;
        if (options.TestAccounts.Count == 0)
        {
            return;
        }

        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(TestAccountSeeder));
        LogSeeding(logger, string.Join(", ", options.TestAccounts));

        // The server admin goes first: on a fresh database it completes the setup, and the others follow it.
        foreach (var account in options.TestAccounts.OrderByDescending(account => account.ServerAdmin))
        {
            await using var scope = app.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            if (await services.GetRequiredService<IAccountRepository>().GetByEmailAsync(account.Email, cancellationToken).ConfigureAwait(false) is not null)
            {
                continue;
            }

            var profileName = string.IsNullOrWhiteSpace(account.ProfileName) ? account.Email.Split('@')[0] : account.ProfileName;
            var setupDone = await services.GetRequiredService<ISetupStore>().IsCompletedAsync(cancellationToken).ConfigureAwait(false);
            Core.Results.Error? error;
            if (account.ServerAdmin && !setupDone)
            {
                var completed = await services.GetRequiredService<CompleteSetupHandler>().HandleAsync(
                    new SetupAdminRequest(account.Email, account.Password, profileName, SeedTimeZone, TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, SeedLanguage, SeedLanguage),
                    cancellationToken).ConfigureAwait(false);
                error = completed.IsFailure ? completed.Error : null;
            }
            else
            {
                var created = await services.GetRequiredService<CreateAccountHandler>().HandleAsync(
                    new CreateAccountRequest(account.Email, account.Password, profileName, IsHousehold: true),
                    cancellationToken).ConfigureAwait(false);
                error = created.IsFailure ? created.Error : null;
            }

            if (error is null)
            {
                LogCreated(logger, account.ServerAdmin && !setupDone);
            }
            else
            {
                LogFailed(logger, error.Code, error.Message);
            }
        }
    }

    [LoggerMessage(EventId = 30, Level = LogLevel.Warning, Message = "Stratos:TestAccounts is set: missing test accounts are created at start ({Accounts}). Use this on a test server only.")]
    private static partial void LogSeeding(ILogger logger, string accounts);

    [LoggerMessage(EventId = 31, Level = LogLevel.Information, Message = "A test account was created (server admin: {ServerAdmin}).")]
    private static partial void LogCreated(ILogger logger, bool serverAdmin);

    [LoggerMessage(EventId = 32, Level = LogLevel.Warning, Message = "A test account could not be created: {Code} {Reason}")]
    private static partial void LogFailed(ILogger logger, string code, string reason);
}
