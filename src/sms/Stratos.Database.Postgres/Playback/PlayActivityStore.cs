// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Playback;

namespace Stratos.Database.Postgres.Playback;

/// <summary>The Postgres implementation of <see cref="IPlayActivityStore"/> (SSM-10.2).</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class PlayActivityStore(IDbConnectionFactory db) : IPlayActivityStore
{
    private static readonly string[] _upserts =
    [
        """
        INSERT INTO play_activity_days (day, plays, watch_ms) VALUES (@Day, @Plays, @WatchMs)
        ON CONFLICT (day) DO UPDATE
        SET plays = play_activity_days.plays + EXCLUDED.plays, watch_ms = play_activity_days.watch_ms + EXCLUDED.watch_ms
        """,
        """
        INSERT INTO play_activity_items (media_item_id, day, plays, watch_ms) VALUES (@MediaItemId, @Day, @Plays, @WatchMs)
        ON CONFLICT (media_item_id, day) DO UPDATE
        SET plays = play_activity_items.plays + EXCLUDED.plays, watch_ms = play_activity_items.watch_ms + EXCLUDED.watch_ms
        """,
        """
        INSERT INTO play_activity_profiles (profile_id, day, plays, watch_ms) VALUES (@ProfileId, @Day, @Plays, @WatchMs)
        ON CONFLICT (profile_id, day) DO UPDATE
        SET plays = play_activity_profiles.plays + EXCLUDED.plays, watch_ms = play_activity_profiles.watch_ms + EXCLUDED.watch_ms
        """,
    ];

    /// <inheritdoc/>
    public async Task AddAsync(Guid profileId, Guid mediaItemId, DateOnly day, int plays, long watchMs, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var parameters = new { ProfileId = profileId, MediaItemId = mediaItemId, Day = day, Plays = plays, WatchMs = watchMs };
        foreach (var sql in _upserts)
        {
            await connection.ExecuteAsync(new CommandDefinition(sql, parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PlayActivityDay>> GetDaysAsync(DateOnly from, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<DayRow>(new CommandDefinition(
            """
            SELECT day AS Day, plays AS Plays, watch_ms AS WatchMs
            FROM play_activity_days
            WHERE day >= @From
            ORDER BY day
            """,
            new { From = from },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(each => new PlayActivityDay(each.Day, (int)each.Plays, each.WatchMs))];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PlayActivityItem>> GetTopItemsAsync(DateOnly from, int limit, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<ItemRow>(new CommandDefinition(
            """
            SELECT a.media_item_id AS ItemId, m.title AS Title, CAST(SUM(a.plays) AS bigint) AS Plays, CAST(SUM(a.watch_ms) AS bigint) AS WatchMs
            FROM play_activity_items a
            JOIN media_items m ON m.id = a.media_item_id
            WHERE a.day >= @From
            GROUP BY a.media_item_id, m.title
            ORDER BY SUM(a.plays) DESC, SUM(a.watch_ms) DESC, a.media_item_id
            LIMIT @Limit
            """,
            new { From = from, Limit = limit },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(each => new PlayActivityItem(each.ItemId, each.Title, (int)each.Plays, each.WatchMs))];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PlayActivityProfile>> GetTopProfilesAsync(DateOnly from, int limit, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<ProfileRow>(new CommandDefinition(
            """
            SELECT a.profile_id AS ProfileId, p.name AS Name, CAST(SUM(a.plays) AS bigint) AS Plays, CAST(SUM(a.watch_ms) AS bigint) AS WatchMs
            FROM play_activity_profiles a
            JOIN profiles p ON p.id = a.profile_id
            WHERE a.day >= @From
            GROUP BY a.profile_id, p.name
            ORDER BY SUM(a.watch_ms) DESC, SUM(a.plays) DESC, a.profile_id
            LIMIT @Limit
            """,
            new { From = from, Limit = limit },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(each => new PlayActivityProfile(each.ProfileId, each.Name, (int)each.Plays, each.WatchMs))];
    }

    /// <inheritdoc/>
    public async Task<int> PruneAsync(DateOnly before, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        foreach (var table in new[] { "play_activity_items", "play_activity_profiles" })
        {
            await connection.ExecuteAsync(new CommandDefinition(
                $"DELETE FROM {table} WHERE day < @Before", new { Before = before }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        var removed = await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM play_activity_days WHERE day < @Before", new { Before = before }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return removed;
    }

    private sealed class DayRow
    {
        public DateOnly Day { get; set; }

        public long Plays { get; set; }

        public long WatchMs { get; set; }
    }

    private sealed class ItemRow
    {
        public Guid ItemId { get; set; }

        public string Title { get; set; } = string.Empty;

        public long Plays { get; set; }

        public long WatchMs { get; set; }
    }

    private sealed class ProfileRow
    {
        public Guid ProfileId { get; set; }

        public string Name { get; set; } = string.Empty;

        public long Plays { get; set; }

        public long WatchMs { get; set; }
    }
}
