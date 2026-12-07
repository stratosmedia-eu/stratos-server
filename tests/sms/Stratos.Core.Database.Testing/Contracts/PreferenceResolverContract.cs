// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Preferences;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behaviour <see cref="IPreferenceResolver"/> must have on every provider (SETTINGS-01): the profile's value wins
/// over the account's, which wins over the server's; another account's profile never counts.
/// </summary>
/// <remarks>Tests of a class share one database, so each uses its own preference key.</remarks>
/// <param name="database">The database of the deriving test class.</param>
public abstract class PreferenceResolverContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _now = new(2026, 10, 22, 19, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies each step of the chain: each level overrides the one before, and removing it falls back again.</summary>
    /// <param name="levels">The levels that hold a value: s = server, a = account, p = profile.</param>
    /// <param name="expected">The scope whose value applies, or null when no level holds one.</param>
    [Theory]
    [InlineData("", null)]
    [InlineData("s", PreferenceScope.Server)]
    [InlineData("sa", PreferenceScope.Account)]
    [InlineData("sap", PreferenceScope.Profile)]
    [InlineData("ap", PreferenceScope.Profile)]
    [InlineData("sp", PreferenceScope.Profile)]
    [InlineData("a", PreferenceScope.Account)]
    public async Task ResolveAsync_LevelsSet_NarrowestWins(string levels, PreferenceScope? expected)
    {
        // Arrange
        var account = await SeedAccountAsync();
        var profileId = account.Profiles[0].Id;
        var key = NewKey();
        await using (var connection = await OpenConnectionAsync())
        {
            if (levels.Contains('s', StringComparison.Ordinal))
            {
                await InsertAsync(connection, "server", null, key, "\"server\"");
            }

            if (levels.Contains('a', StringComparison.Ordinal))
            {
                await InsertAsync(connection, "account", account.Id, key, "\"account\"");
            }

            if (levels.Contains('p', StringComparison.Ordinal))
            {
                await InsertAsync(connection, "profile", profileId, key, "\"profile\"");
            }
        }

        // Act
        var resolved = await (await GetAsync<IPreferenceResolver>()).ResolveAsync(account.Id, profileId, key, Cancel);

        // Assert
        if (expected is { } scope)
        {
            resolved.Should().Be(new ResolvedPreference(key, $"\"{scope.ToString().ToLowerInvariant()}\"", scope));
        }
        else
        {
            resolved.Should().BeNull();
        }
    }

    /// <summary>Verifies that without a profile the account's value applies, not a profile's.</summary>
    [Fact]
    public async Task ResolveAsync_NoProfile_UsesTheAccountsValue()
    {
        // Arrange
        var account = await SeedAccountAsync();
        var key = NewKey();
        await using (var connection = await OpenConnectionAsync())
        {
            await InsertAsync(connection, "account", account.Id, key, "[\"hr\",\"en\"]");
            await InsertAsync(connection, "profile", account.Profiles[0].Id, key, "[\"de\"]");
        }

        // Act
        var resolved = await (await GetAsync<IPreferenceResolver>()).ResolveAsync(account.Id, null, key, Cancel);

        // Assert
        resolved.Should().Be(new ResolvedPreference(key, "[\"hr\",\"en\"]", PreferenceScope.Account));
    }

    /// <summary>
    /// Verifies that the profile of another account is ignored: passing its ID with your account gives your own chain,
    /// never the other profile's value.
    /// </summary>
    [Fact]
    public async Task ResolveAsync_ProfileOfAnotherAccount_IsIgnored()
    {
        // Arrange
        var mine = await SeedAccountAsync();
        var theirs = await SeedAccountAsync();
        var key = NewKey();
        await using (var connection = await OpenConnectionAsync())
        {
            await InsertAsync(connection, "server", null, key, "\"server\"");
            await InsertAsync(connection, "profile", theirs.Profiles[0].Id, key, "\"theirs\"");
        }

        // Act
        var resolved = await (await GetAsync<IPreferenceResolver>()).ResolveAsync(mine.Id, theirs.Profiles[0].Id, key, Cancel);

        // Assert
        resolved.Should().Be(new ResolvedPreference(key, "\"server\"", PreferenceScope.Server));
    }

    /// <summary>Verifies that another account's value never reaches this account.</summary>
    [Fact]
    public async Task ResolveAsync_OtherAccountsValue_IsIgnored()
    {
        // Arrange
        var mine = await SeedAccountAsync();
        var theirs = await SeedAccountAsync();
        var key = NewKey();
        await using (var connection = await OpenConnectionAsync())
        {
            await InsertAsync(connection, "account", theirs.Id, key, "\"theirs\"");
        }

        // Act
        var resolved = await (await GetAsync<IPreferenceResolver>()).ResolveAsync(mine.Id, mine.Profiles[0].Id, key, Cancel);

        // Assert
        resolved.Should().BeNull();
    }

    private static string NewKey() => "test." + Guid.CreateVersion7().ToString("N");

    private static Task<int> InsertAsync(System.Data.Common.DbConnection connection, string scope, Guid? scopeId, string key, string value) =>
        connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO preferences (id, scope, scope_id, key, value, updated_at) VALUES (@id, @scope, @scopeId, @key, @value, @now)",
            new { id = Guid.CreateVersion7(), scope, scopeId, key, value, now = _now },
            cancellationToken: Cancel));
}
