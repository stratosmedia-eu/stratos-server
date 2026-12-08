// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data;
using System.Text;
using System.Text.Json;
using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Core.Items.Queries;
using Stratos.Core.Items.Tags;
using Stratos.Database.Postgres.Access;
using Stratos.Sdk;

namespace Stratos.Database.Postgres.Items;

/// <summary>The PostgreSQL implementation of <see cref="IItemBrowseQueries"/>.</summary>
/// <remarks>
/// Every statement carries the visibility predicate (DECISIONS.md D-13). The order and the filters are built from
/// a closed list, never from caller text: values go through parameters.
/// </remarks>
/// <param name="db">Opens the connections.</param>
internal sealed partial class ItemBrowseQueries(IDbConnectionFactory db) : IItemBrowseQueries
{
    private static readonly string _sortNameKey = BuildSortNameKey();

    private const string Collation = " COLLATE \"und-x-icu\"";

    // The first unplayed regular episode after the last one played, per series (PROG-02.2). Specials (season 0) neither start a
    // series' trail nor are suggested. A next episode that is already started belongs to "Continue watching", not here.
    private const string NextUpSql = $"""
        WITH eps AS (
            SELECT i.id AS id, se.id AS series_id,
                   COALESCE(sn.index_number, 0) AS season_no, COALESCE(i.index_number, 0) AS episode_no,
                   COALESCE(s.is_played, FALSE) AS played, COALESCE(s.position_ms, 0) AS position_ms, s.last_played_at AS last_played_at
            FROM media_items AS i
            JOIN media_items AS sn ON sn.id = i.parent_id AND sn.kind = 'season'
            JOIN media_items AS se ON se.id = sn.parent_id AND se.kind = 'series'
            LEFT JOIN playback_states AS s ON s.media_item_id = i.id AND s.profile_id = @ProfileId
            WHERE i.kind = 'episode' AND {Visibility.Item}
        ),
        last_seen AS (
            SELECT series_id, season_no, episode_no, last_played_at,
                   ROW_NUMBER() OVER (PARTITION BY series_id ORDER BY last_played_at DESC, season_no DESC, episode_no DESC) AS rn
            FROM eps
            WHERE played AND last_played_at IS NOT NULL AND season_no > 0
        ),
        following AS (
            SELECT e.id AS id, e.position_ms AS position_ms, l.last_played_at AS series_played_at,
                   ROW_NUMBER() OVER (PARTITION BY e.series_id ORDER BY e.season_no, e.episode_no, e.id) AS rn
            FROM eps AS e
            JOIN last_seen AS l ON l.series_id = e.series_id AND l.rn = 1
            WHERE NOT e.played AND e.season_no > 0
              AND (e.season_no > l.season_no OR (e.season_no = l.season_no AND e.episode_no > l.episode_no))
        )
        SELECT id FROM following WHERE rn = 1 AND position_ms = 0 ORDER BY series_played_at DESC, id LIMIT @Limit
        """;

    // The episode to play next in one series (CAPI-04): the first unplayed regular episode after the last one played, or the first
    // regular episode when none was played. Unlike NextUpSql it keeps an episode that is already started (the client shows "Resume").
    private const string NextUpForSeriesSql = $"""
        WITH eps AS (
            SELECT i.id AS id, se.id AS series_id,
                   COALESCE(sn.index_number, 0) AS season_no, COALESCE(i.index_number, 0) AS episode_no,
                   COALESCE(s.is_played, FALSE) AS played, s.last_played_at AS last_played_at
            FROM media_items AS i
            JOIN media_items AS sn ON sn.id = i.parent_id AND sn.kind = 'season'
            JOIN media_items AS se ON se.id = sn.parent_id AND se.kind = 'series' AND se.id = @SeriesId
            LEFT JOIN playback_states AS s ON s.media_item_id = i.id AND s.profile_id = @ProfileId
            WHERE i.kind = 'episode' AND {Visibility.Item}
        ),
        last_seen AS (
            SELECT series_id, season_no, episode_no,
                   ROW_NUMBER() OVER (PARTITION BY series_id ORDER BY last_played_at DESC, season_no DESC, episode_no DESC) AS rn
            FROM eps
            WHERE played AND last_played_at IS NOT NULL AND season_no > 0
        )
        SELECT e.id
        FROM eps AS e
        LEFT JOIN last_seen AS l ON l.series_id = e.series_id AND l.rn = 1
        WHERE NOT e.played AND e.season_no > 0
          AND (l.series_id IS NULL OR e.season_no > l.season_no OR (e.season_no = l.season_no AND e.episode_no > l.episode_no))
        ORDER BY e.season_no, e.episode_no, e.id
        LIMIT 1
        """;

    // A stack's position belongs to the film. Count the standalone file only when the scan has no numbered part 1.
    internal const string TimelineDuration = """
        CASE WHEN i.kind = 'movie' THEN (
            SELECT CASE
                WHEN count(*) = 0 OR (count(*) = 1 AND min(part.part_number) = 1) THEN i.duration_ms
                WHEN count(file.duration_ms) <> count(*) THEN NULL
                WHEN min(part.part_number) = 1 THEN CAST(sum(file.duration_ms) AS bigint)
                ELSE CAST(i.duration_ms + sum(file.duration_ms) AS bigint)
            END
            FROM media_item_parts AS part JOIN media_items AS file ON file.id = part.id
            WHERE part.media_item_id = i.id AND part.missing_since IS NULL AND file.kind = 'moviePart'
        ) ELSE i.duration_ms END
        """;

    private const string SelectItem = $"""
        SELECT i.id, i.library_id, l.media_type, i.parent_id, i.kind, i.title, i.sort_title, i.year, {TimelineDuration} AS duration_ms, i.duration_ms AS file_duration_ms,
               i.index_number, i.index_number_end, i.path, i.external_ids, i.date_added, i.date_modified, f.size_bytes,
               p.kind AS parent_kind, p.title AS parent_title, p.index_number AS parent_index_number,
               p.parent_id AS grandparent_id, g.title AS grandparent_title,
               CASE WHEN i.kind IN ('series', 'season') THEN (SELECT count(*) FROM media_items AS c WHERE c.parent_id = i.id) END AS child_count,
               CASE WHEN i.kind IN ('series', 'season') THEN (
                   SELECT count(*) FROM media_items AS c
                   LEFT JOIN playback_states AS cs ON cs.media_item_id = c.id AND cs.profile_id = @ProfileId
                   WHERE c.kind = 'episode'
                     AND (c.parent_id = i.id OR c.parent_id IN (SELECT m.id FROM media_items AS m WHERE m.parent_id = i.id))
                     AND NOT COALESCE(cs.is_played, FALSE)) END AS unplayed_count,
               CASE WHEN i.kind = 'movie' THEN (
                   SELECT count(*) + CASE WHEN min(part.part_number) = 1 THEN 0 ELSE 1 END
                   FROM media_item_parts AS part JOIN media_items AS file ON file.id = part.id
                   WHERE part.media_item_id = i.id AND part.missing_since IS NULL AND file.kind = 'moviePart'
               ) ELSE 0 END AS movie_part_count,
               COALESCE(s.play_count, 0) AS user_play_count,
               s.position_ms AS user_position_ms, s.is_played AS user_is_played, s.last_played_at AS user_last_played_at, (SELECT pr.stars FROM profile_ratings AS pr WHERE pr.media_item_id = i.id AND pr.profile_id = @ProfileId) AS user_rating_halves,
               EXISTS (SELECT 1 FROM profile_watchlist AS pw WHERE pw.item_id = i.id AND pw.profile_id = @ProfileId) AS user_is_favorite
        FROM media_items AS i
        JOIN libraries AS l ON l.id = i.library_id
        LEFT JOIN media_item_files AS f ON f.media_item_id = i.id
        LEFT JOIN media_items AS p ON p.id = i.parent_id
        LEFT JOIN media_items AS g ON g.id = p.parent_id
        LEFT JOIN playback_states AS s ON s.media_item_id = CASE WHEN i.kind = 'moviePart' THEN i.parent_id ELSE i.id END AND s.profile_id = @ProfileId
        LEFT JOIN media_item_texts AS t ON t.media_item_id = i.id
        """;

    private const string SelectView = """
        SELECT l.id, l.name, l.created_at, l.content, l.media_type,
               EXISTS (SELECT 1 FROM media_items AS m WHERE m.library_id = l.id AND m.kind = 'movie') AS has_movies,
               EXISTS (SELECT 1 FROM media_items AS m WHERE m.library_id = l.id AND m.kind = 'series') AS has_series
        FROM libraries AS l
        """;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<BrowseView>> ListViewsAsync(Guid profileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<BrowseViewRow>(new CommandDefinition(
            $"""
            {SelectView}
            WHERE l.media_type = 'video' AND {Visibility.Library}
            ORDER BY l.name{Collation}, l.id
            """,
            new { ProfileId = profileId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToView())];
    }

    /// <inheritdoc/>
    public async Task<BrowseView?> GetViewAsync(Guid id, Guid profileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<BrowseViewRow>(new CommandDefinition(
            $"{SelectView} WHERE l.id = @Id AND {Visibility.Library}",
            new { Id = id, ProfileId = profileId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToView();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<(string Letter, int ItemCount)>> ListLettersAsync(
        Guid profileId, Guid libraryId, IReadOnlyList<ItemKind> kinds, CancellationToken cancellationToken = default)
    {
        var parameters = new DynamicParameters(new { ProfileId = profileId, LibraryId = libraryId });
        var where = new StringBuilder("i.library_id = @LibraryId AND i.parent_id IS NULL AND i.kind <> 'moviePart' AND ").Append(Visibility.Item);
        AddKinds(kinds, where, parameters);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<(string Letter, int ItemCount)>(new CommandDefinition(
            $"""
            SELECT left({_sortNameKey}, 1) AS letter, count(*)::int
            FROM media_items AS i
            WHERE {where}
            GROUP BY letter
            ORDER BY letter
            """,
            parameters,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows];
    }

    /// <inheritdoc/>
    public async Task<BrowsePage> QueryAsync(BrowseQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfNegative(query.StartIndex);
        if (query.Limit is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(query), "The limit must not be negative.");
        }

        if (!query.IncludeTotalCount && query.Limit == 0)
        {
            return new BrowsePage([], 0);
        }

        var parameters = new DynamicParameters();
        parameters.Add("ProfileId", query.ProfileId);
        var where = BuildWhere(query, parameters);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var total = query.IncludeTotalCount
            ? await connection.ExecuteScalarAsync<long>(new CommandDefinition(
                "SELECT count(*) FROM media_items AS i LEFT JOIN media_items AS p ON p.id = i.parent_id"
                + " LEFT JOIN playback_states AS s ON s.media_item_id = CASE WHEN i.kind = 'moviePart' THEN i.parent_id ELSE i.id END AND s.profile_id = @ProfileId WHERE " + where,
                parameters,
                cancellationToken: cancellationToken)).ConfigureAwait(false)
            : 0;

        var items = new List<BrowseItem>();
        if ((!query.IncludeTotalCount || total > query.StartIndex) && query.Limit != 0)
        {
            parameters.Add("Limit", query.Limit, DbType.Int32);
            parameters.Add("Offset", query.StartIndex);
            var rows = await connection.QueryAsync<BrowseItemRow>(new CommandDefinition(
                SelectItem + " WHERE " + where + BuildOrder(query.Sort) + " LIMIT @Limit OFFSET @Offset",
                parameters,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            var listed = rows.Select(row => row.ToItem()).ToArray();
            if (query.IncludeFolderTags)
            {
                var tags = await LoadTagsAsync(connection, listed.Select(item => item.Id), cancellationToken).ConfigureAwait(false);
                items.AddRange(listed.Select(item => tags.TryGetValue(item.Id, out var own) ? item with { Tags = own } : item));
            }
            else
            {
                items.AddRange(listed);
            }
        }

        return new BrowsePage(items, checked((int)total));
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<BrowseItem>> ListNextUpAsync(Guid profileId, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        if (limit == 0)
        {
            return [];
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var ids = (await connection.QueryAsync<Guid>(new CommandDefinition(
            NextUpSql, new { ProfileId = profileId, Limit = limit }, cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
        if (ids.Length == 0)
        {
            return [];
        }

        // The ids come back in the order of the trail, which the item query does not know: put the items in that order.
        var page = await QueryAsync(new BrowseQuery { ProfileId = profileId, Recursive = true, Ids = ids }, cancellationToken).ConfigureAwait(false);
        var byId = page.Items.ToDictionary(item => item.Id);
        return [.. ids.Where(byId.ContainsKey).Select(id => byId[id])];
    }

    /// <inheritdoc/>
    public async Task<BrowseItem?> GetNextUpForSeriesAsync(Guid profileId, Guid seriesId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var id = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            NextUpForSeriesSql, new { ProfileId = profileId, SeriesId = seriesId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return id is null ? null : await GetAsync(id.Value, profileId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<ItemSegmentTarget?> GetSegmentTargetAsync(Guid id, Guid profileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.QuerySingleOrDefaultAsync<ItemSegmentTarget>(new CommandDefinition(
            $"""
            SELECT CASE WHEN i.kind = 'episode' THEN i.parent_id END AS season_id
            FROM media_items AS i
            WHERE i.id = @Id AND {Visibility.Item}
            """,
            new { Id = id, ProfileId = profileId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<BrowseItem?> GetAsync(Guid id, Guid profileId, CancellationToken cancellationToken = default)
    {
        var parameters = new { Id = id, ProfileId = profileId };

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<BrowseItemRow>(new CommandDefinition(
            SelectItem + " WHERE i.id = @Id AND " + Visibility.Item, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var streams = await connection.QueryAsync<MediaStreamRow>(new CommandDefinition(
            """
            SELECT media_item_id, stream_index, kind, codec, profile, level, bitrate, language, title, is_default, is_forced,
                   width, height, frame_rate, bit_depth, hdr, channels, sample_rate, language_tag
            FROM media_streams
            WHERE media_item_id = @Id
            ORDER BY stream_index
            """,
            parameters,
            cancellationToken: cancellationToken)).ConfigureAwait(false);

        var subtitles = (await connection.QueryAsync<ExternalSubtitleRow>(new CommandDefinition(
            $"SELECT {ExternalSubtitleRow.Columns} FROM subtitle_files WHERE media_item_id = @Id ORDER BY path COLLATE \"C\"",
            parameters,
            cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();

        // The certification of the profile's own country first, as in MediaItemQueries (D-13).
        var certification = await connection.QueryFirstOrDefaultAsync<string>(new CommandDefinition(
            """
            SELECT r.certification
            FROM media_item_ratings AS r
            WHERE r.media_item_id = @Id
            ORDER BY CASE
                         WHEN r.country = (SELECT a.rating_country FROM profiles AS p JOIN accounts AS a ON a.id = p.account_id WHERE p.id = @ProfileId) THEN 0
                         WHEN (SELECT a.rating_country FROM profiles AS p JOIN accounts AS a ON a.id = p.account_id WHERE p.id = @ProfileId) IN ('HR', 'AT', 'SI') AND r.country = 'DE' THEN 1
                         WHEN r.country = (SELECT value #>> '{}' FROM server_settings WHERE key = 'ratings.country') THEN 2
                         WHEN r.country = 'US' THEN 3
                         ELSE 4
                     END,
                     r.country
            LIMIT 1
            """,
            parameters,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        var itemTags = await LoadTagsAsync(connection, [id], cancellationToken).ConfigureAwait(false);
        var detail = row.ToItem(streams, certification, subtitles);
        return itemTags.TryGetValue(id, out var ownTags) ? detail with { Tags = ownTags } : detail;
    }

    // The folder tags (ORG-02) of the listed items, in alphabetical order; items without tags are absent.
    private static async Task<Dictionary<Guid, string[]>> LoadTagsAsync(System.Data.IDbConnection connection, IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var idList = ids.Distinct().ToArray();
        if (idList.Length == 0)
        {
            return [];
        }

        var rows = await connection.QueryAsync<TagRow>(new CommandDefinition(
            "SELECT item_id, tag FROM item_folder_tags WHERE item_id = ANY(@Ids)",
            new { Ids = idList.ToArray() },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return rows.GroupBy(row => row.ItemId)
            .ToDictionary(group => group.Key, group => group.Select(row => row.Tag).Order(StringComparer.CurrentCultureIgnoreCase).ToArray());
    }

    private sealed class TagRow
    {
        public Guid ItemId { get; set; }

        public required string Tag { get; set; }
    }

    private static string BuildWhere(BrowseQuery query, DynamicParameters parameters)
    {
        var where = new StringBuilder(Visibility.Item);
        where.Append(query.IncludeMovieParts
            ? " AND (i.kind <> 'moviePart' OR EXISTS (SELECT 1 FROM media_item_parts AS part WHERE part.id = i.id AND part.missing_since IS NULL))"
            : " AND i.kind <> 'moviePart'");
        if (query.ParentId is { } parent)
        {
            parameters.Add("ParentId", parent);

            // The parent is a library (its top-level items, or everything in it) or an item (its children, or everything below it).
            where.Append(query.Recursive
                ? " AND (i.library_id = @ParentId OR i.parent_id = @ParentId OR p.parent_id = @ParentId)"
                : " AND (i.parent_id = @ParentId OR (i.library_id = @ParentId AND i.parent_id IS NULL))");
        }
        else if (!query.Recursive)
        {
            where.Append(" AND i.parent_id IS NULL");
        }

        AddKinds(query.Kinds, where, parameters);
        AddNameFilter(query.NameFilter, where, parameters);

        if (query.Ids.Count > 0)
        {
            parameters.Add("Ids", query.Ids.Distinct().ToArray());
            where.Append(" AND i.id = ANY(@Ids)");
        }

        if (query.PersonIds.Count > 0)
        {
            parameters.Add("PersonIds", query.PersonIds.Distinct().ToArray());
            where.Append(" AND EXISTS (SELECT 1 FROM credits AS c WHERE c.media_item_id = i.id AND c.person_id = ANY(@PersonIds))");
        }

        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var escaped = query.SearchTerm.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
            parameters.Add("Search", "%" + escaped + "%");
            where.Append(" AND (lower(i.title) LIKE lower(@Search) ESCAPE '\\'");
            if (query.SearchCreditNames)
            {
                where.Append("""
                     OR EXISTS (SELECT 1 FROM credits AS c JOIN people AS person ON person.id = c.person_id
                                WHERE c.media_item_id = i.id AND lower(person.name COLLATE "und-x-icu") LIKE lower(@Search COLLATE "und-x-icu") ESCAPE '\')
                    """);
            }

            where.Append(')');
        }

        if (query.Resumable)
        {
            where.Append(" AND COALESCE(s.position_ms, 0) > 0 AND NOT COALESCE(s.is_played, FALSE) AND (s.hidden_at IS NULL OR s.last_played_at > s.hidden_at)");
        }

        if (query.Played is { } played)
        {
            where.Append(played ? " AND COALESCE(s.is_played, FALSE)" : " AND NOT COALESCE(s.is_played, FALSE)");
        }

        if (query.Genres.Count > 0)
        {
            parameters.Add("Genres", query.Genres.Select(genre => genre.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToArray());
            where.Append(" AND EXISTS (SELECT 1 FROM media_item_genres AS mg WHERE mg.media_item_id = i.id AND lower(mg.name) = ANY(@Genres))");
        }

        if (query.Studios.Count > 0)
        {
            parameters.Add("Studios", query.Studios.Select(studio => studio.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
            where.Append(" AND EXISTS (SELECT 1 FROM media_item_companies AS c WHERE c.media_item_id = i.id"
                + " AND c.kind = 'studio' AND lower(c.name) IN (SELECT lower(value) FROM unnest(@Studios) AS names(value)))");
        }

        if (query.OfficialRatings.Count > 0)
        {
            parameters.Add("OfficialRatings", query.OfficialRatings.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
            where.Append(" AND EXISTS (SELECT 1 FROM media_item_ratings AS r WHERE r.media_item_id = i.id"
                + " AND lower(r.certification) IN (SELECT lower(value) FROM unnest(@OfficialRatings) AS labels(value)))");
        }

        if (query.ProviderIds.Count > 0)
        {
            parameters.Add("ProviderIds", JsonSerializer.Serialize(query.ProviderIds.Distinct()));
            where.Append("""
                 AND EXISTS (SELECT 1 FROM jsonb_to_recordset(CAST(@ProviderIds AS jsonb)) AS wanted("Provider" text, "Value" text)
                             WHERE i.external_ids ->> wanted."Provider" = wanted."Value")
                """);
        }

        if (query.YearFrom is { } yearFrom)
        {
            parameters.Add("YearFrom", yearFrom);
            where.Append(" AND i.year >= @YearFrom");
        }

        if (query.YearTo is { } yearTo)
        {
            parameters.Add("YearTo", yearTo);
            where.Append(" AND i.year <= @YearTo");
        }

        if (query.Years.Count > 0)
        {
            parameters.Add("Years", query.Years.Distinct().ToArray());
            where.Append(" AND i.year = ANY(@Years)");
        }

        if (query.InWatchlist is { } listed)
        {
            where.Append(listed ? " AND" : " AND NOT").Append(" EXISTS (SELECT 1 FROM profile_watchlist AS pw WHERE pw.item_id = i.id AND pw.profile_id = @ProfileId)");
        }

        if (!string.IsNullOrWhiteSpace(query.Tag))
        {
            parameters.Add("Tag", FolderTag.KeyOf(query.Tag));
            where.Append(" AND EXISTS (SELECT 1 FROM item_folder_tags AS ft WHERE ft.item_id = i.id AND ft.tag_key = @Tag)");
        }

        if (query.ParentIndexNumber is { } number)
        {
            parameters.Add("ParentIndexNumber", number);
            where.Append(" AND p.index_number = @ParentIndexNumber");
        }

        return where.ToString();
    }

    private static void AddKinds(IReadOnlyList<ItemKind> kinds, StringBuilder where, DynamicParameters parameters)
    {
        if (kinds.Count > 0)
        {
            parameters.Add("Kinds", kinds.Select(kind => kind.Value).Distinct(StringComparer.Ordinal).ToArray());
            where.Append(" AND i.kind = ANY(@Kinds)");
        }
    }

    private static void AddNameFilter(BrowseNameFilter filter, StringBuilder where, DynamicParameters parameters)
    {
        if (filter.StartsWith is { } prefix)
        {
            parameters.Add("NameStartsWith", prefix);
            where.Append(" AND starts_with(").Append(_sortNameKey).Append(", @NameStartsWith)");
        }

        if (filter.LessThan is { } upper)
        {
            parameters.Add("NameLessThan", upper);
            where.Append(" AND ").Append(_sortNameKey).Append(" < @NameLessThan");
        }

        if (filter.StartsWithOrGreater is { } lower)
        {
            parameters.Add("NameStartsWithOrGreater", lower);
            where.Append(" AND ").Append(_sortNameKey).Append(" >= @NameStartsWithOrGreater");
        }
    }

    // Build the expression from the same fixed Latin substitutions as SQLite, with PostgreSQL's native Unicode normalization.
    private static string BuildSortNameKey()
    {
        var folded = $"""regexp_replace(normalize(i.sort_title, NFD) COLLATE "C", '{BrowseNameFilter.CombiningMarks}', '', 'g')""";
        foreach (var (from, to) in BrowseNameFilter.Expansions)
        {
            folded = $"replace({folded}, '{from}', '{to}')";
        }

        folded = $"translate({folded}, '{BrowseNameFilter.FoldFrom}', '{BrowseNameFilter.FoldTo}')";
        return $$"""(regexp_replace({{folded}}, '^([^A-Z]|$)', E'#\\1') COLLATE "C")""";
    }

    private static string BuildOrder(IReadOnlyList<BrowseSort> sort)
    {
        var order = new StringBuilder(" ORDER BY ");
        foreach (var key in sort)
        {
            var direction = key.Descending ? " DESC" : string.Empty;
            order.Append(key.Field switch
            {
                BrowseSortField.Title => "i.sort_title" + Collation + direction,
                BrowseSortField.DateAdded => "i.date_added" + direction,
                BrowseSortField.Year => "i.year IS NULL, i.year" + direction,
                BrowseSortField.ReleaseDate => "COALESCE(i.release_date, i.first_air_date, i.episode_air_date, make_date(i.year, 1, 1))" + direction + " NULLS LAST",
                BrowseSortField.IndexNumber => "i.index_number IS NULL, i.index_number" + direction,
                BrowseSortField.ParentIndexNumber => "p.index_number IS NULL, p.index_number" + direction,
                BrowseSortField.LastPlayed => "s.last_played_at IS NULL, s.last_played_at" + direction,
                BrowseSortField.PlayCount => "COALESCE(s.play_count, 0)" + direction,
                BrowseSortField.CommunityRating => "t.community_rating IS NULL, t.community_rating" + direction,
                BrowseSortField.Duration => "duration_ms" + direction + " NULLS LAST",
                BrowseSortField.Random => "random()",
                _ => throw new ArgumentOutOfRangeException(nameof(sort), key.Field, "Unknown sort field."),
            }).Append(", ");
        }

        // Ties go by the sort title, then the identifier, so every order is total and pages never overlap.
        return order.Append("i.sort_title" + Collation + ", i.id").ToString();
    }
}
