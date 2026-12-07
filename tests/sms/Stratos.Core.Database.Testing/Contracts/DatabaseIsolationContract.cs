// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// Checks the test harness itself: a test class writes into its own database. Each provider derives two
/// classes from this one, which run in parallel and must not see each other's rows.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class DatabaseIsolationContract(TestDatabase database)
{
    private static readonly DateTimeOffset _now = new(2026, 10, 11, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that rows written by another test class running at the same time are not visible here.</summary>
    [Fact]
    public async Task ServerSettings_ParallelTestClass_SeesOnlyItsOwnRows()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var key = GetType().Name;
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO server_settings (key, value, updated_at) VALUES (@key, '{}', @now)",
            new { key, now = _now },
            cancellationToken: cancellationToken));

        // Act: wait so the other class can write too.
        await Task.Delay(500, cancellationToken);
        var keys = (await connection.QueryAsync<string>(new CommandDefinition("SELECT key FROM server_settings", cancellationToken: cancellationToken))).ToArray();

        // Assert
        keys.Should().Equal(key);
    }
}
