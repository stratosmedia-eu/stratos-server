// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Core.Items.Queries;
using Stratos.Sdk.Items;
using Stratos.Sdk.Paging;

namespace Stratos.Database.Postgres.Items;

/// <summary>The PostgreSQL implementation of <see cref="IMediaItemQueries"/>.</summary>
/// <remarks>
/// Every statement carries <see cref="Visible"/>, the one place the visibility filter (DECISIONS.md D-13) is
/// written for items. Today a profile sees everything once it exists; the account library access of AUTH-05.2
/// and the rating rules of PROF replace this predicate and nothing else here.
/// </remarks>
/// <param name="db">Opens the connections.</param>
internal sealed class MediaItemQueries(IDbConnectionFactory db) : IMediaItemQueries
{
    private const string Visible = Access.Visibility.Item;

    private const string SelectSummary = $"""
        SELECT i.id, i.library_id, l.media_type, i.parent_id, i.kind, i.title, i.year, {ItemBrowseQueries.TimelineDuration} AS duration_ms, i.external_ids, i.release_date, i.first_air_date, i.last_air_date, i.series_status, i.original_language, i.edition, i.popularity, i.vote_count, i.date_added,
               s.position_ms AS user_position_ms, s.is_played AS user_is_played, s.last_played_at AS user_last_played_at,
               ro.offline_since AS root_offline_since
        FROM media_items AS i
        JOIN libraries AS l ON l.id = i.library_id
        LEFT JOIN library_roots AS ro ON ro.id = i.root_id
        LEFT JOIN playback_states AS s ON s.media_item_id = i.id AND s.profile_id = @ProfileId
        """;

    // Numbered siblings first, in number order (the episodes of a season); the unnumbered after them, by title.
    private const string DefaultCollation = "\"und-x-icu\"";
    private const string CroatianCollation = "\"hr-x-icu\"";

    private const string OrderByNumberThenTitle = " ORDER BY i.index_number IS NULL, i.index_number, i.sort_title COLLATE " + DefaultCollation + ", i.id";

    private const string OrderByTitle = " ORDER BY i.sort_title COLLATE " + DefaultCollation + ", i.id";

    // The language of the profile (or of the server) decides the order (I18N-04); the collation is one of our own constants, never input.
    private const string SortLanguageSql = """
        SELECT p.language AS profile_language,
               (SELECT value::text FROM server_settings WHERE key = 'server.language') AS server_language
        FROM profiles AS p
        WHERE p.id = @ProfileId
        """;

    // A server without ICU has no "hr-x-icu"; the default order then stays (checked once).
    private static int _croatianCollation;

    // A library that shows collections instead of their titles (COLL-03.1): the top-level titles that no server collection
    // holds, and the server collections that hold at least one title of the library the profile may see, by one name order.
    // A title in several collections shows each collection once; a title in none shows itself. Profile collections do not collapse.
    private const string CollapsedEntries = $$"""
        SELECT i.id, i.library_id, l.media_type, i.parent_id, i.kind, i.title, i.year, {{ItemBrowseQueries.TimelineDuration}} AS duration_ms, i.external_ids, i.date_added,
               s.position_ms AS user_position_ms, s.is_played AS user_is_played, s.last_played_at AS user_last_played_at,
               ro.offline_since AS root_offline_since, i.sort_title AS sort_key
        FROM media_items AS i
        JOIN libraries AS l ON l.id = i.library_id
        LEFT JOIN library_roots AS ro ON ro.id = i.root_id
        LEFT JOIN playback_states AS s ON s.media_item_id = i.id AND s.profile_id = @ProfileId
        WHERE i.library_id = @LibraryId AND i.parent_id IS NULL AND {{Visible}}
          AND NOT EXISTS (SELECT 1 FROM collection_items AS held JOIN collections AS owner ON owner.id = held.collection_id
                          WHERE held.item_id = i.id AND owner.profile_id IS NULL)
        UNION ALL
        SELECT c.id, l.id, l.media_type, NULL::uuid, 'collection', c.name,
               (SELECT min(m.year) FROM collection_items AS held JOIN media_items AS m ON m.id = held.item_id
                WHERE held.collection_id = c.id AND m.library_id = @LibraryId),
               NULL::bigint, '{}'::jsonb, c.date_created, NULL::bigint, NULL::boolean, NULL::timestamptz, NULL::timestamptz, c.sort_name
        FROM collections AS c
        JOIN libraries AS l ON l.id = @LibraryId
        WHERE c.profile_id IS NULL
          AND EXISTS (SELECT 1 FROM collection_items AS held JOIN media_items AS i ON i.id = held.item_id
                      WHERE held.collection_id = c.id AND i.library_id = @LibraryId AND {{Visible}})
        """;

    private const string CollapsedColumns = "u.id, u.library_id, u.media_type, u.parent_id, u.kind, u.title, u.year, u.duration_ms, u.external_ids, u.date_added, u.user_position_ms, u.user_is_played, u.user_last_played_at, u.root_offline_since";

    private const string ListCollapsedSql = "SELECT " + CollapsedColumns + " FROM (" + CollapsedEntries + ") AS u ORDER BY u.sort_key COLLATE " + DefaultCollation + ", u.id LIMIT @Limit OFFSET @Offset";

    private const string CountCollapsedSql = "SELECT count(*) FROM (" + CollapsedEntries + ") AS u";

    private const string CollapseSql = "SELECT collections_collapse FROM libraries WHERE id = @LibraryId";

    /// <summary>
    /// The statement behind a library page. Migration 0008 builds the index it is read from; the provider's
    /// tests check the plan of exactly this text.
    /// </summary>
    internal const string ListByLibrarySql = SelectSummary + ListByLibraryFilter + OrderByTitle + " LIMIT @Limit OFFSET @Offset";

    private const string ListByLibraryFilter = " WHERE i.library_id = @LibraryId AND i.parent_id IS NULL AND " + Visible;

    /// <inheritdoc/>
    public async Task<PagedResult<MediaItemSummaryDto>> ListByLibraryAsync(
        Guid libraryId,
        Guid profileId,
        PageRequest page,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!page.IsValid)
        {
            throw new ArgumentException("The page request is out of range. Validate or normalize it first.", nameof(page));
        }

        var (items, total) = await ListByLibraryAsync(libraryId, profileId, page.Offset, page.PageSize, includeTotalCount: true, cancellationToken).ConfigureAwait(false);
        return PagedResult.Create(items, page, total);
    }

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<MediaItemSummaryDto> Items, int TotalCount)> ListByLibraryAsync(
        Guid libraryId, Guid profileId, long offset, int limit, bool includeTotalCount, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        if (limit == 0 && !includeTotalCount)
        {
            return ([], 0);
        }

        var parameters = new { LibraryId = libraryId, ProfileId = profileId, Limit = limit, Offset = offset };
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var collapse = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(CollapseSql, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var total = includeTotalCount
            ? await connection.ExecuteScalarAsync<long>(new CommandDefinition(
                collapse ? CountCollapsedSql : "SELECT count(*) FROM media_items AS i" + ListByLibraryFilter,
                parameters, cancellationToken: cancellationToken)).ConfigureAwait(false)
            : 0;
        if (limit == 0)
        {
            return ([], checked((int)total));
        }

        var collation = await GetCollationAsync(connection, profileId, cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<ItemSummaryRow>(new CommandDefinition(
            WithCollation(collapse ? ListCollapsedSql : ListByLibrarySql, collation), parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return ([.. rows.Select(row => row.ToSummaryDto())], checked((int)total));
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MediaItemSummaryDto>> ListChildrenAsync(
        Guid parentId,
        Guid profileId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var collation = await GetCollationAsync(connection, profileId, cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<ItemSummaryRow>(new CommandDefinition(
            WithCollation(SelectSummary + " WHERE i.parent_id = @ParentId AND i.kind <> 'moviePart' AND " + Visible + OrderByNumberThenTitle, collation),
            new { ParentId = parentId, ProfileId = profileId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToSummaryDto())];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MediaItemSummaryDto>> GetSummariesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        // No profile asks (the empty identifier joins no progress); the caller picks the audience, see the interface.
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<ItemSummaryRow>(new CommandDefinition(
            SelectSummary + " WHERE i.kind <> 'moviePart' AND i.id = ANY(@Ids)",
            new { ProfileId = Guid.Empty, Ids = ids.Distinct().ToArray() },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToSummaryDto())];
    }

    private static string WithCollation(string sql, string collation) =>
        collation == DefaultCollation ? sql : sql.Replace("COLLATE " + DefaultCollation, "COLLATE " + collation, StringComparison.Ordinal);

    private static async Task<string> GetCollationAsync(System.Data.Common.DbConnection connection, Guid profileId, CancellationToken cancellationToken)
    {
        var language = await connection.QuerySingleOrDefaultAsync<SortLanguageRow>(
            new CommandDefinition(SortLanguageSql, new { ProfileId = profileId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (SortLanguage.Resolve(language?.ProfileLanguage, language?.ServerLanguage) is null)
        {
            return DefaultCollation;
        }

        if (Volatile.Read(ref _croatianCollation) == 0)
        {
            var exists = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                "SELECT EXISTS (SELECT 1 FROM pg_collation WHERE collname = 'hr-x-icu')", cancellationToken: cancellationToken)).ConfigureAwait(false);
            Volatile.Write(ref _croatianCollation, exists ? 1 : 2);
        }

        return Volatile.Read(ref _croatianCollation) == 1 ? CroatianCollation : DefaultCollation;
    }

    /// <inheritdoc/>
    public async Task<MediaItemDetailDto?> GetDetailAsync(Guid id, Guid profileId, CancellationToken cancellationToken = default)
    {
        var parameters = new { Id = id, ProfileId = profileId };

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<ItemSummaryRow>(new CommandDefinition(
            SelectSummary + " WHERE i.id = @Id AND " + Visible, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var streams = await connection.QueryAsync<MediaStreamRow>(new CommandDefinition(
            """
            SELECT media_item_id, stream_index, kind, codec, profile, level, bitrate, language, title, is_default, is_forced,
                   width, height, frame_rate, bit_depth, hdr, channels, sample_rate,
                   color_primaries, color_transfer, color_matrix, color_range, chroma_subsampling, codec_tag, reference_frames, channel_layout, language_tag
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

        // The certification of the profile's own country first (D-13); the server default and the
        // Croatia-to-Germany rule come with the rating rules of PROF.
        var rating = await connection.QueryFirstOrDefaultAsync<ContentRatingRow>(new CommandDefinition(
            """
            SELECT r.media_item_id, r.country, r.certification, r.min_age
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

        var companies = (await connection.QueryAsync<ItemCompanyRow>(new CommandDefinition(
            "SELECT media_item_id, kind, position, name FROM media_item_companies WHERE media_item_id = @Id ORDER BY kind, position",
            parameters,
            cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
        var productionCountries = (await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT country FROM media_item_production_countries WHERE media_item_id = @Id",
            parameters,
            cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
        var keywords = (await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT keyword FROM media_item_keywords WHERE media_item_id = @Id",
            parameters,
            cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();

        var childCount = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT count(*) FROM media_items AS i WHERE i.parent_id = @Id AND i.kind <> 'moviePart' AND " + Visible, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row.ToDetailDto(streams, rating, checked((int)childCount), subtitles, companies, productionCountries, keywords);
    }
}
