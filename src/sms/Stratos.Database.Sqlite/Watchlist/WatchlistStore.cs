// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Watchlist;

namespace Stratos.Database.Sqlite.Watchlist;

/// <summary>The Sqlite implementation of <see cref="IWatchlistStore"/> (PROG-06).</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class WatchlistStore(IDbConnectionFactory db) : IWatchlistStore
{
    private const string Insert = "INSERT INTO profile_watchlist (profile_id, item_id, added_at) VALUES (@ProfileId, @ItemId, @AddedAt) ON CONFLICT (profile_id, item_id) DO NOTHING";
    private const string Delete = "DELETE FROM profile_watchlist WHERE profile_id = @ProfileId AND item_id = @ItemId";
    private const string Count = "SELECT COUNT(*) FROM profile_watchlist AS w JOIN media_items AS i ON i.id = w.item_id WHERE w.profile_id = @ProfileId AND " + Access.Visibility.Item;
    private const string Page = "SELECT w.item_id FROM profile_watchlist AS w JOIN media_items AS i ON i.id = w.item_id WHERE w.profile_id = @ProfileId AND " + Access.Visibility.Item + " ORDER BY w.added_at DESC LIMIT @Limit OFFSET @Offset";
    private const string Contains = "SELECT item_id FROM profile_watchlist WHERE profile_id = @ProfileId AND item_id IN (@ItemIds)";

    /// <inheritdoc/>
    public async Task AddAsync(Guid profileId, Guid itemId, DateTimeOffset addedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(Insert, new { ProfileId = profileId, ItemId = itemId, AddedAt = addedAt }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> RemoveAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(Delete, new { ProfileId = profileId, ItemId = itemId }, cancellationToken: cancellationToken)).ConfigureAwait(false) > 0;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlySet<Guid>> ContainsAsync(Guid profileId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default)
    {
        if (itemIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var (sql, parameters) = Expand(Contains, profileId, itemIds, "Item", "ItemIds");
        var found = await connection.QueryAsync<Guid>(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return found.ToHashSet();
    }

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<Guid> ItemIds, int Total)> ListAsync(Guid profileId, int offset, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var total = await connection.ExecuteScalarAsync<long>(new CommandDefinition(Count, new { ProfileId = profileId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var rows = await connection.QueryAsync<Guid>(new CommandDefinition(Page, new { ProfileId = profileId, Offset = offset, Limit = limit }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return ([.. rows], (int)total);
    }

    private static (string Sql, DynamicParameters Parameters) Expand(string sql, Guid profileId, IReadOnlyCollection<Guid> ids, string prefix, string list)
    {
        var parameters = new DynamicParameters();
        parameters.Add("ProfileId", profileId);
        var names = new List<string>();
        foreach (var id in ids)
        {
            var name = prefix + names.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            parameters.Add(name, id);
            names.Add("@" + name);
        }

        return (sql.Replace("@" + list, string.Join(", ", names), StringComparison.Ordinal), parameters);
    }
}
