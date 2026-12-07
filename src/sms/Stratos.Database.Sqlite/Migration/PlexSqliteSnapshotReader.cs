// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;
using Dapper;
using Microsoft.Data.Sqlite;
using Stratos.Core.Migration.Plex;
using Stratos.Core.Results;

namespace Stratos.Database.Sqlite.Migration;

/// <summary>
/// Reads a copy of Plex's <c>library.db</c> (MIG-01.2). The file is opened read-only and never written. The tables and columns
/// come from our own study of the schema (PLEX-R1); a file that lacks one is refused before anything is read.
/// </summary>
public sealed class PlexSqliteSnapshotReader : IPlexSnapshotReader
{
    // Plex's type numbers for metadata_items.
    private const int Movie = 1;
    private const int Show = 2;
    private const int Season = 3;
    private const int Episode = 4;
    private const int PlexCollectionType = 18;

    // Plex's tag types: collection, marker (intro, credits), external ID.
    private const int CollectionTag = 2;
    private const int MarkerTag = 12;
    private const int ExternalIdTag = 314;

    private static readonly Regex _externalId = new(@"^(?<provider>tmdb|imdb|tvdb)://(?<id>[^/?\s]+)$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));

    private static readonly Dictionary<string, string[]> _required = new(StringComparer.Ordinal)
    {
        ["metadata_items"] = ["id", "parent_id", "metadata_type", "guid", "title", "index", "user_thumb_url", "deleted_at"],
        ["media_items"] = ["id", "metadata_item_id", "deleted_at"],
        ["media_parts"] = ["media_item_id", "file", "size", "deleted_at"],
        ["tags"] = ["id", "tag", "tag_type"],
        ["taggings"] = ["metadata_item_id", "tag_id", "text", "time_offset", "end_time_offset"],
        ["metadata_item_settings"] = ["account_id", "guid", "rating", "view_offset", "view_count", "last_viewed_at"],
        ["play_queue_generators"] = ["playlist_id", "metadata_item_id", "uri"],
    };

    /// <inheritdoc/>
    public async Task<Result<PlexSnapshot>> ReadAsync(string databasePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(databasePath);
        if (!File.Exists(databasePath))
        {
            return PlexImportErrors.DatabaseUnreadable;
        }

        try
        {
            var connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString();
            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition("PRAGMA query_only = 1", cancellationToken: cancellationToken)).ConfigureAwait(false);

            var missing = await MissingAsync(connection, cancellationToken).ConfigureAwait(false);
            return missing.Count > 0 ? PlexImportErrors.SchemaUnknown(missing) : await ReadAllAsync(connection, cancellationToken).ConfigureAwait(false);
        }
        catch (SqliteException)
        {
            return PlexImportErrors.DatabaseUnreadable;
        }
    }

    private static async Task<List<string>> MissingAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var missing = new List<string>();
        foreach (var (table, columns) in _required)
        {
            var present = (await connection.QueryAsync<string>(new CommandDefinition($"SELECT name FROM pragma_table_info('{table}')", cancellationToken: cancellationToken)).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
            missing.AddRange(columns.Where(column => !present.Contains(column)).Select(column => $"{table}.{column}"));
        }

        return missing;
    }

    private static async Task<PlexSnapshot> ReadAllAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        async Task<List<T>> Query<T>(string sql, object? parameters = null) =>
            (await connection.QueryAsync<T>(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false)).ToList();

        var items = await Query<ItemRow>(
            """
            SELECT id AS Id, metadata_type AS Type, parent_id AS ParentId, guid AS ItemGuid, "index" AS "Index", user_thumb_url AS PosterUrl
            FROM metadata_items
            WHERE metadata_type IN (@Movie, @Show, @Season, @Episode) AND deleted_at IS NULL
            """,
            new { Movie, Show, Season, Episode });
        var ids = (await Query<IdRow>(
            "SELECT tg.metadata_item_id AS ItemId, t.tag AS Tag FROM taggings AS tg JOIN tags AS t ON t.id = tg.tag_id WHERE t.tag_type = @ExternalIdTag", new { ExternalIdTag }))
            .Select(row => (row.ItemId, Match: _externalId.Match(row.Tag ?? string.Empty)))
            .Where(row => row.Match.Success)
            .ToLookup(row => row.ItemId, row => (row.Match.Groups["provider"].Value, row.Match.Groups["id"].Value));
        var files = (await Query<FileRow>(
            """
            SELECT mi.metadata_item_id AS ItemId, p.file AS Path, COALESCE(p.size, 0) AS SizeBytes
            FROM media_parts AS p JOIN media_items AS mi ON mi.id = p.media_item_id
            WHERE p.deleted_at IS NULL AND mi.deleted_at IS NULL AND p.file IS NOT NULL
            """))
            .ToLookup(row => row.ItemId, row => new PlexFile(row.Path, row.SizeBytes));

        var plexItems = items.Select(row => new PlexItem(
            row.Id,
            row.Type switch { Movie => PlexItemKind.Movie, Show => PlexItemKind.Show, Season => PlexItemKind.Season, _ => PlexItemKind.Episode },
            row.ParentId,
            row.ItemGuid ?? string.Empty,
            (int?)row.Index,
            ids[row.Id].GroupBy(pair => pair.Item1).ToDictionary(group => group.Key, group => group.First().Item2),
            [.. files[row.Id]],
            string.IsNullOrEmpty(row.PosterUrl) ? null : row.PosterUrl)).ToList();

        var states = (await Query<StateRow>("SELECT account_id AS AccountId, guid AS ItemGuid, COALESCE(view_offset, 0) AS ViewOffsetMs, COALESCE(view_count, 0) AS ViewCount, rating AS Rating, last_viewed_at AS LastViewedAtUnix FROM metadata_item_settings WHERE guid IS NOT NULL"))
            .Select(row => new PlexWatchState(row.AccountId, row.ItemGuid, row.ViewOffsetMs, (int)row.ViewCount, row.Rating, row.LastViewedAtUnix)).ToList();
        var markers = (await Query<MarkerRow>(
            "SELECT tg.metadata_item_id AS ItemId, tg.text AS Kind, tg.time_offset AS StartMs, tg.end_time_offset AS EndMs FROM taggings AS tg JOIN tags AS t ON t.id = tg.tag_id WHERE t.tag_type = @MarkerTag AND tg.time_offset IS NOT NULL AND tg.end_time_offset IS NOT NULL",
            new { MarkerTag }))
            .Select(row => new PlexMarker(row.ItemId, (row.Kind ?? string.Empty).ToLowerInvariant(), row.StartMs, row.EndMs)).ToList();

        var posters = (await Query<NamedUrl>("SELECT title AS Name, user_thumb_url AS Url FROM metadata_items WHERE metadata_type = @PlexCollectionType AND deleted_at IS NULL", new { PlexCollectionType }))
            .GroupBy(row => row.Name ?? string.Empty, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First().Url, StringComparer.Ordinal);
        var collections = (await Query<MemberRow>(
            "SELECT t.tag AS Name, tg.metadata_item_id AS ItemId FROM tags AS t LEFT JOIN taggings AS tg ON tg.tag_id = t.id WHERE t.tag_type = @CollectionTag",
            new { CollectionTag }))
            .GroupBy(row => row.Name ?? string.Empty, StringComparer.Ordinal)
            .Select(group => new PlexCollectionGroup(group.Key, [.. group.Where(row => row.ItemId is not null).Select(row => row.ItemId!.Value)], posters.GetValueOrDefault(group.Key) is { Length: > 0 } url ? url : null)).ToList();

        var playlists = (await Query<PlaylistRow>("SELECT g.playlist_id AS PlaylistId, g.metadata_item_id AS ItemId, g.uri AS Uri FROM play_queue_generators AS g JOIN metadata_items AS m ON m.id = g.playlist_id WHERE m.metadata_type = 15"))
            .GroupBy(row => row.PlaylistId)
            .Select(group => new PlexPlaylist([.. group.Where(row => row.ItemId is not null).Select(row => row.ItemId!.Value)], group.Any(row => row.ItemId is null))).ToList();

        var accounts = states.Select(state => state.AccountId).Distinct().Order().ToList();
        return new PlexSnapshot(plexItems, states, markers, collections, playlists, accounts);
    }

    private sealed record ItemRow(long Id, long Type, long? ParentId, string? ItemGuid, long? Index, string? PosterUrl);

    private sealed record IdRow(long ItemId, string? Tag);

    private sealed record FileRow(long ItemId, string Path, long SizeBytes);

    private sealed record StateRow(long AccountId, string ItemGuid, long ViewOffsetMs, long ViewCount, double? Rating, long? LastViewedAtUnix);

    private sealed record MarkerRow(long ItemId, string? Kind, long StartMs, long EndMs);

    private sealed record NamedUrl(string? Name, string? Url);

    private sealed record MemberRow(string? Name, long? ItemId);

    private sealed record PlaylistRow(long PlaylistId, long? ItemId, string? Uri);
}
