// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Server;

namespace Stratos.Database.Sqlite.Server;

/// <summary>The SQLite implementation of <see cref="IServerSettingStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class ServerSettingStore(IDbConnectionFactory db) : IServerSettingStore
{
    private const string Select = "SELECT key AS Key, value AS JsonValue FROM server_settings WHERE key = @Key";

    private const string Upsert = """
        INSERT INTO server_settings (key, value, updated_at)
        VALUES (@Key, @JsonValue, @UpdatedAt)
        ON CONFLICT (key) DO UPDATE SET value = EXCLUDED.value, updated_at = EXCLUDED.updated_at
        """;

    /// <inheritdoc/>
    public async Task<ServerSetting?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.QuerySingleOrDefaultAsync<ServerSetting>(new CommandDefinition(Select, new { Key = key }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task SetAsync(ServerSetting setting, DateTimeOffset changedAt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(setting);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(Upsert, new { setting.Key, setting.JsonValue, UpdatedAt = changedAt }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }
}
