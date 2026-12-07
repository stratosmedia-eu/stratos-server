// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Accounts;
using Stratos.Core.Server;
using Stratos.Core.Setup;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// What every provider's <see cref="ISetupStore"/> must do. One test, because a database is set up only once:
/// it walks through the life of a new server.
/// </summary>
/// <param name="database">The database of the test class, without accounts.</param>
public abstract class SetupStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private const int Callers = 8;
    private static readonly DateTimeOffset _completedAt = new(2026, 10, 12, 9, 30, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies the acceptance rule of AUTH-02 ("setup can't be called twice"), also for callers at the same moment:
    /// a new server is not set up; of eight callers exactly one wins; afterwards the server holds that caller's
    /// account and settings and nothing of the others, and a later call is refused too.
    /// </summary>
    [Fact]
    public async Task CompleteAsync_SeveralCallersAtOnce_ExactlyOneWinsAndOnlyItsDataIsStored()
    {
        // Arrange
        var store = await GetAsync<ISetupStore>();
        var accounts = Enumerable.Range(0, Callers).Select(_ => TestDataFactory.CreateAccount()).ToArray();
        var before = await store.IsCompletedAsync(Cancel);

        // Act
        var results = await Task.WhenAll(accounts.Select((account, caller) => Task.Run(
            () => store.CompleteAsync(account, [new ServerSetting("server.language", $"\"l{caller}\""), new ServerSetting("server.timeZone", "\"UTC\"")], _completedAt, Cancel),
            Cancel)));
        var late = await store.CompleteAsync(TestDataFactory.CreateAccount(), [new ServerSetting("server.language", "\"late\"")], _completedAt.AddMinutes(1), Cancel);

        // Assert
        before.Should().BeFalse();
        results.Count(result => result.IsSuccess).Should().Be(1);
        results.Where(result => result.IsFailure).Should().AllSatisfy(result => result.Error.Should().Be(SetupErrors.AlreadyCompleted));
        late.Error.Should().Be(SetupErrors.AlreadyCompleted);
        (await store.IsCompletedAsync(Cancel)).Should().BeTrue();

        var winner = Array.FindIndex(results, result => result.IsSuccess);
        await using var connection = await OpenConnectionAsync();
        var ids = (await connection.QueryAsync<Guid>(new CommandDefinition("SELECT id FROM accounts", cancellationToken: Cancel))).ToArray();
        ids.Should().Equal(accounts[winner].Id);
        var stored = await (await GetAsync<IAccountRepository>()).GetByIdAsync(accounts[winner].Id, Cancel);
        stored.Should().BeEquivalentTo(accounts[winner], options => options.Excluding(each => each.Path.EndsWith("AvatarId", StringComparison.Ordinal)));

        var keys = (await connection.QueryAsync<string>(new CommandDefinition("SELECT key FROM server_settings ORDER BY key", cancellationToken: Cancel))).ToArray();
        keys.Should().Equal("server.language", "server.timeZone", ISetupStore.CompletedAtKey);
        var language = await connection.ExecuteScalarAsync<string>(new CommandDefinition(
            "SELECT CAST(value AS text) FROM server_settings WHERE key = 'server.language'", cancellationToken: Cancel));
        language.Should().Be($"\"l{winner}\"");
        var marker = await connection.ExecuteScalarAsync<string>(new CommandDefinition(
            "SELECT CAST(value AS text) FROM server_settings WHERE key = @Key", new { Key = ISetupStore.CompletedAtKey }, cancellationToken: Cancel));
        marker.Should().Be("\"2026-10-12T09:30:00Z\"");
    }
}
