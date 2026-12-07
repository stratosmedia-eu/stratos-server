// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>Checks migration 0033 (PQ-04) on every provider: an audit checkpoint must name its algorithm and key.</summary>
/// <param name="database">The provider's assembly fixture.</param>
public abstract class CheckpointKeySchemaContract(DatabaseFixture database)
{
    private const string Insert = """
        INSERT INTO audit_checkpoints (id, seq, head_hash, occurred_at_ms, server_id, schema_version, alg, kid, signature)
        VALUES (@id, 1, @hash, 1, @serverId, 1, @alg, @kid, @signature)
        """;

    /// <summary>Verifies that <c>alg</c> and <c>kid</c> exist and are required.</summary>
    [Fact]
    public async Task ApplyAll_FreshDatabase_CheckpointsHaveRequiredAlgAndKid()
    {
        // Arrange
        await using var connection = await database.OpenMigratedDatabaseAsync(TestContext.Current.CancellationToken);

        // Act
        var columns = await database.GetColumnsAsync(connection, TestContext.Current.CancellationToken);

        // Assert
        columns.Where(column => column.TableName == "audit_checkpoints" && column.ColumnName is "alg" or "kid")
            .Select(column => (column.ColumnName, column.IsNullable))
            .Should().BeEquivalentTo([("alg", false), ("kid", false)]);
    }

    /// <summary>Verifies that a checkpoint with its algorithm and key ID is stored, and one without a key ID is refused.</summary>
    [Fact]
    public async Task Insert_CheckpointWithAndWithoutKeyId_OnlyTheFirstIsStored()
    {
        // Arrange
        await using var connection = await database.OpenMigratedDatabaseAsync(TestContext.Current.CancellationToken);
        await ExecuteAsync(connection, Insert, Parameters("0123456789abcdef"));

        // Act
        var act = () => ExecuteAsync(connection, Insert.Replace("VALUES (@id, 1,", "VALUES (@id, 2,", StringComparison.Ordinal), Parameters(null));

        // Assert
        var exception = (await act.Should().ThrowAsync<DbException>()).Which;
        (await database.ReadViolationAsync(exception, connection, TestContext.Current.CancellationToken))!.Kind.Should().Be(ViolationKind.NotNull);
        (await connection.QuerySingleAsync<string>("SELECT kid FROM audit_checkpoints")).Should().Be("0123456789abcdef");
    }

    private static object Parameters(string? kid) => new
    {
        id = Guid.CreateVersion7(),
        hash = new byte[32],
        serverId = Guid.CreateVersion7(),
        alg = "EdDSA",
        kid,
        signature = new byte[64],
    };

    private static Task<int> ExecuteAsync(DbConnection connection, string sql, object parameters) =>
        connection.ExecuteAsync(new CommandDefinition(sql, parameters, cancellationToken: TestContext.Current.CancellationToken));
}
