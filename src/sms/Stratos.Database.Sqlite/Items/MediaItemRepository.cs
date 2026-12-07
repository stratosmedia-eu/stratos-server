// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;
using Microsoft.Data.Sqlite;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Core.Items;
using Stratos.Core.Results;

namespace Stratos.Database.Sqlite.Items;

/// <summary>The SQLite implementation of <see cref="IMediaItemRepository"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class MediaItemRepository(IDbConnectionFactory db) : IMediaItemRepository
{
    private const string SelectItem = """
        SELECT id, library_id, parent_id, kind, title, sort_title, year, root_id, path, duration_ms, index_number, index_number_end, external_ids, release_date, first_air_date, last_air_date, episode_air_date, series_status, original_language, edition, popularity, vote_count, date_added, date_modified
        FROM media_items
        """;

    private const string SelectCompanies = """
        SELECT media_item_id, kind, position, name
        FROM media_item_companies
        """;

    private const string SelectCountries = """
        SELECT country
        FROM media_item_production_countries
        WHERE media_item_id = @Id
        ORDER BY country
        """;

    private const string SelectKeywords = """
        SELECT keyword
        FROM media_item_keywords
        WHERE media_item_id = @Id
        ORDER BY keyword
        """;

    private const string SelectRatings = """
        SELECT media_item_id, country, certification, min_age
        FROM media_item_ratings
        """;

    private const string InsertItem = """
        INSERT INTO media_items (id, library_id, parent_id, kind, title, sort_title, year, root_id, path, duration_ms, index_number, index_number_end, external_ids, release_date, first_air_date, last_air_date, episode_air_date, series_status, original_language, edition, popularity, vote_count, date_added, date_modified)
        VALUES (@Id, @LibraryId, @ParentId, @Kind, @Title, @SortTitle, @Year, @RootId, @Path, @DurationMs, @IndexNumber, @IndexNumberEnd, @ExternalIds, @ReleaseDate, @FirstAirDate, @LastAirDate, @EpisodeAirDate, @SeriesStatus, @OriginalLanguage, @Edition, @Popularity, @VoteCount, @DateAdded, @DateModified)
        """;

    private const string UpdateItem = """
        UPDATE media_items
        SET library_id = @LibraryId, parent_id = @ParentId, kind = @Kind, title = @Title, sort_title = @SortTitle, year = @Year,
            root_id = @RootId, path = @Path, duration_ms = @DurationMs, index_number = @IndexNumber, index_number_end = @IndexNumberEnd, external_ids = @ExternalIds,
            release_date = @ReleaseDate, first_air_date = @FirstAirDate, last_air_date = @LastAirDate, episode_air_date = @EpisodeAirDate, series_status = @SeriesStatus,
            original_language = @OriginalLanguage, edition = @Edition, popularity = @Popularity, vote_count = @VoteCount,
            date_added = @DateAdded, date_modified = @DateModified
        WHERE id = @Id
        """;

    private const string InsertCompany = """
        INSERT INTO media_item_companies (media_item_id, kind, position, name)
        VALUES (@MediaItemId, @Kind, @Position, @Name)
        """;

    private const string InsertCountry = """
        INSERT INTO media_item_production_countries (media_item_id, country)
        VALUES (@MediaItemId, @Country)
        """;

    private const string InsertKeyword = """
        INSERT INTO media_item_keywords (media_item_id, keyword)
        VALUES (@MediaItemId, @Keyword)
        """;

    private const string DeleteCompanies = "DELETE FROM media_item_companies WHERE media_item_id = @Id";

    private const string DeleteCountries = "DELETE FROM media_item_production_countries WHERE media_item_id = @Id";

    private const string DeleteKeywords = "DELETE FROM media_item_keywords WHERE media_item_id = @Id";

    private const string InsertRating = """
        INSERT INTO media_item_ratings (media_item_id, country, certification, min_age)
        VALUES (@MediaItemId, @Country, @Certification, @MinAge)
        """;

    // ENG-04: a rate the server measured for this version of the file goes back into a video stream that again states none.
    private const string KeepMeasuredBitrate = """
        UPDATE media_streams
        SET bitrate = (SELECT m.bitrate
                       FROM media_bitrate_measurements AS m
                       JOIN media_item_files AS f ON f.media_item_id = m.media_item_id AND f.size_bytes = m.size_bytes AND f.modified_at = m.modified_at
                       WHERE m.media_item_id = media_streams.media_item_id AND m.stream_index = media_streams.stream_index)
        WHERE media_item_id = @ItemId AND kind = 'video' AND bitrate IS NULL
        """;

    private const string InsertStream = """
        INSERT INTO media_streams (media_item_id, stream_index, kind, codec, profile, level, bitrate, language, title, is_default, is_forced,
                                   width, height, frame_rate, bit_depth, hdr, channels, sample_rate,
                                   color_primaries, color_transfer, color_matrix, color_range, chroma_subsampling, codec_tag, reference_frames, channel_layout, language_tag)
        VALUES (@MediaItemId, @StreamIndex, @Kind, @Codec, @Profile, @Level, @Bitrate, @Language, @Title, @IsDefault, @IsForced,
                @Width, @Height, @FrameRate, @BitDepth, @Hdr, @Channels, @SampleRate,
                @ColorPrimaries, @ColorTransfer, @ColorMatrix, @ColorRange, @ChromaSubsampling, @CodecTag, @ReferenceFrames, @ChannelLayout, @LanguageTag)
        """;

    /// <inheritdoc/>
    public async Task<MediaItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<MediaItemRow>(
            new CommandDefinition(SelectItem + " WHERE id = @Id", new { Id = id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row is null ? null : await WithChildrenAsync(connection, row, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<MediaItem?> GetByPathAsync(Guid rootId, string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<MediaItemRow>(
            new CommandDefinition(SelectItem + " WHERE root_id = @RootId AND path = @Path", new { RootId = rootId, Path = path }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row is null ? null : await WithChildrenAsync(connection, row, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MediaItem>> GetChildrenAsync(Guid parentId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<MediaItemRow>(
            new CommandDefinition(
                SelectItem + " WHERE parent_id = @ParentId ORDER BY index_number IS NULL, index_number, sort_title COLLATE stratos_unicode, id",
                new { ParentId = parentId },
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        var ratings = (await connection.QueryAsync<ContentRatingRow>(
            new CommandDefinition(
                """
                SELECT r.media_item_id, r.country, r.certification, r.min_age
                FROM media_item_ratings AS r
                JOIN media_items AS i ON i.id = r.media_item_id
                WHERE i.parent_id = @ParentId
                """,
                new { ParentId = parentId },
                cancellationToken: cancellationToken)).ConfigureAwait(false))
            .ToLookup(rating => rating.MediaItemId);
        var companies = (await connection.QueryAsync<ItemCompanyRow>(
            new CommandDefinition(
                """
                SELECT c.media_item_id, c.kind, c.position, c.name
                FROM media_item_companies AS c
                JOIN media_items AS i ON i.id = c.media_item_id
                WHERE i.parent_id = @ParentId
                """,
                new { ParentId = parentId },
                cancellationToken: cancellationToken)).ConfigureAwait(false))
            .ToLookup(company => company.MediaItemId);
        var countries = (await connection.QueryAsync<ItemValueRow>(
            new CommandDefinition(
                """
                SELECT c.media_item_id AS MediaItemId, c.country AS Value
                FROM media_item_production_countries AS c
                JOIN media_items AS i ON i.id = c.media_item_id
                WHERE i.parent_id = @ParentId
                """,
                new { ParentId = parentId },
                cancellationToken: cancellationToken)).ConfigureAwait(false))
            .ToLookup(country => country.MediaItemId, country => country.Value);
        var keywords = (await connection.QueryAsync<ItemValueRow>(
            new CommandDefinition(
                """
                SELECT k.media_item_id AS MediaItemId, k.keyword AS Value
                FROM media_item_keywords AS k
                JOIN media_items AS i ON i.id = k.media_item_id
                WHERE i.parent_id = @ParentId
                """,
                new { ParentId = parentId },
                cancellationToken: cancellationToken)).ConfigureAwait(false))
            .ToLookup(keyword => keyword.MediaItemId, keyword => keyword.Value);
        return [.. rows.Select(row => row.ToEntity(ratings[row.Id], companies[row.Id], countries[row.Id], keywords[row.Id]))];
    }

    /// <inheritdoc/>
    public async Task<Result> AddAsync(MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await connection.ExecuteAsync(new CommandDefinition(InsertItem, MediaItemRow.From(item), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(InsertRating, GetRatingRows(item), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            await WriteDetailsAsync(connection, transaction, item, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }
        catch (SqliteException exception)
        {
            if (await SqliteConflict.GetUniqueRuleAsync(exception, connection, cancellationToken).ConfigureAwait(false) == "media_items_root_path_key")
            {
                return MediaItemErrors.PathTaken;
            }

            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<Result> UpdateAsync(MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var updated = await connection.ExecuteAsync(new CommandDefinition(UpdateItem, MediaItemRow.From(item), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            if (updated == 0)
            {
                return MediaItemErrors.NotFound(item.Id);
            }

            await connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM media_item_ratings WHERE media_item_id = @Id", new { item.Id }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(InsertRating, GetRatingRows(item), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            await WriteDetailsAsync(connection, transaction, item, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }
        catch (SqliteException exception)
        {
            if (await SqliteConflict.GetUniqueRuleAsync(exception, connection, cancellationToken).ConfigureAwait(false) == "media_items_root_path_key")
            {
                return MediaItemErrors.PathTaken;
            }

            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var deleted = await connection.ExecuteAsync(
            new CommandDefinition("DELETE FROM media_items WHERE id = @Id", new { Id = id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return deleted > 0;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MediaStream>> GetStreamsAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<MediaStreamRow>(
            new CommandDefinition(
                """
                SELECT media_item_id, stream_index, kind, codec, profile, level, bitrate, language, title, is_default, is_forced,
                       width, height, frame_rate, bit_depth, hdr, channels, sample_rate,
                       color_primaries, color_transfer, color_matrix, color_range, chroma_subsampling, codec_tag, reference_frames, channel_layout, language_tag
                FROM media_streams
                WHERE media_item_id = @ItemId
                ORDER BY stream_index
                """,
                new { ItemId = itemId },
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToEntity())];
    }

    /// <inheritdoc/>
    public async Task<Result> ReplaceStreamsAsync(Guid itemId, IReadOnlyList<MediaStream> streams, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(streams);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // The transaction holds the write lock from its start, so the item cannot be deleted before it ends.
        var exists = await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT 1 FROM media_items WHERE id = @ItemId", new { ItemId = itemId }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (exists is null)
        {
            return MediaItemErrors.NotFound(itemId);
        }

        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM media_streams WHERE media_item_id = @ItemId", new { ItemId = itemId }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            InsertStream, streams.Select(stream => MediaStreamRow.From(itemId, stream)).ToArray(), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            KeepMeasuredBitrate, new { ItemId = itemId }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    private sealed record ItemValueRow(Guid MediaItemId, string Value);

    private static ContentRatingRow[] GetRatingRows(MediaItem item) =>
        [.. item.Ratings.Select(rating => ContentRatingRow.From(item.Id, rating))];

    private static async Task WriteDetailsAsync(DbConnection connection, DbTransaction transaction, MediaItem item, CancellationToken cancellationToken)
    {
        // A write replaces every list of the item, as the provider's refresh does (VID-08 design note, section 1).
        await connection.ExecuteAsync(new CommandDefinition(DeleteCompanies, new { Id = item.Id }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(DeleteCountries, new { Id = item.Id }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(DeleteKeywords, new { Id = item.Id }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(InsertCountry, item.ProductionCountries.Select(country => new { MediaItemId = item.Id, Country = country }).ToArray(), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(InsertKeyword, item.Keywords.Select(keyword => new { MediaItemId = item.Id, Keyword = keyword }).ToArray(), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var companies = item.Studios.Select((name, index) => new ItemCompanyRow { MediaItemId = item.Id, Kind = "studio", Position = index, Name = name })
            .Concat(item.Networks.Select((name, index) => new ItemCompanyRow { MediaItemId = item.Id, Kind = "network", Position = index, Name = name }))
            .ToArray();
        await connection.ExecuteAsync(new CommandDefinition(InsertCompany, companies, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    private static async Task<MediaItem> WithChildrenAsync(DbConnection connection, MediaItemRow row, CancellationToken cancellationToken)
    {
        var ratings = await connection.QueryAsync<ContentRatingRow>(
            new CommandDefinition(SelectRatings + " WHERE media_item_id = @Id", new { row.Id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var companies = await connection.QueryAsync<ItemCompanyRow>(
            new CommandDefinition(SelectCompanies + " WHERE media_item_id = @Id", new { row.Id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var countries = await connection.QueryAsync<string>(
            new CommandDefinition(SelectCountries, new { Id = row.Id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var keywords = await connection.QueryAsync<string>(
            new CommandDefinition(SelectKeywords, new { Id = row.Id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row.ToEntity(ratings, companies, countries, keywords);
    }
}
