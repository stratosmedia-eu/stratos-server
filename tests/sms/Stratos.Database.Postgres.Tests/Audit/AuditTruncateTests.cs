// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;

namespace Stratos.Database.Postgres.Tests.Audit;

/// <summary>
/// TRUNCATE on the audit tables is refused (AUD-02c.2, migration 0039). PostgreSQL only: SQLite has no TRUNCATE, and its
/// "DELETE FROM" is covered by the provider contracts.
/// </summary>
/// <param name="database">The database of this test class.</param>
public sealed class AuditTruncateTests(PostgresTestDatabase database) : IClassFixture<PostgresTestDatabase>
{
    /// <summary>Verifies that TRUNCATE fails on each audit table, also while the retention job's maintenance flag is on.</summary>
    /// <param name="table">The audit table.</param>
    [Theory]
    [InlineData("audit_entries")]
    [InlineData("audit_checkpoints")]
    [InlineData("audit_anchors")]
    public async Task Truncate_AuditTable_IsRefused(string table)
    {
        // Arrange
        await using var connection = await database.OpenConnectionAsync(TestContext.Current.CancellationToken);
        await connection.ExecuteAsync("UPDATE audit_maintenance SET active = TRUE");

        // Act
        var act = () => connection.ExecuteAsync($"TRUNCATE {table}");

        // Assert
        (await act.Should().ThrowAsync<DbException>()).Which.Message.Should().Contain("append-only").And.Contain("TRUNCATE");
        await connection.ExecuteAsync("UPDATE audit_maintenance SET active = FALSE");
    }
}
