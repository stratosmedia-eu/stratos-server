// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data;
using System.Globalization;
using System.Text.Json.Nodes;
using Dapper;
using Stratos.Core.Database;
using Stratos.Core.People;
using Stratos.Sdk;

namespace Stratos.Database.Postgres.People;

/// <summary>The Postgres implementation of <see cref="IPersonStore"/>: person records and their credits (VID-08.2c).</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class PersonStore(IDbConnectionFactory db) : IPersonStore
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string SELECT_RECORD = "SELECT id AS Id, name AS Name, biography AS Biography, CAST(birth_date AS text) AS BirthDate, CAST(death_date AS text) AS DeathDate, birthplace AS Birthplace, main_department AS MainDepartment, CAST(external_ids AS text) AS ExternalIds, social_handles AS SocialHandles, CAST(fetched_at AS text) AS FetchedAt FROM people WHERE id = @Id";
    private const string COUNT_VISIBLE = "SELECT COUNT(*) FROM credits AS c JOIN media_items AS i ON i.id = c.media_item_id WHERE c.person_id = @PersonId AND " + Access.Visibility.Item;
    private const string UPDATE_RECORD = "UPDATE people SET biography = @Biography, birth_date = CAST(@BirthDate AS date), death_date = CAST(@DeathDate AS date), birthplace = @Birthplace, main_department = @MainDepartment, external_ids = CAST(@ExternalIds AS jsonb), social_handles = @SocialHandles, fetched_at = CAST(@FetchedAt AS timestamptz) WHERE id = @Id";
    private const string SELECT_CREDITS = "SELECT c.media_item_id AS ItemId, i.title AS Title, i.year AS Year, c.kind AS CreditKind, c.character AS Role, c.job AS Job, c.department AS Department FROM credits AS c JOIN media_items AS i ON i.id = c.media_item_id WHERE c.person_id = @PersonId AND " + Access.Visibility.Item + " ORDER BY i.sort_title, c.position LIMIT @Limit OFFSET @Offset";

    private const string VisibleCredits = "FROM credits AS c JOIN media_items AS i ON i.id = c.media_item_id WHERE c.person_id = p.id AND " + Access.Visibility.Item;

    private const string SearchName = """
        (@PersonId IS NULL OR p.id = @PersonId)
          AND (@Name IS NULL OR lower(p.name COLLATE "und-x-icu") LIKE lower(@Name COLLATE "und-x-icu") ESCAPE '\')
        """;

    /// <inheritdoc/>
    public async Task<PersonRecord?> GetAsync(Guid personId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            SELECT_RECORD,
            new { Id = personId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row is null ? null : ToRecord(row);
    }

    /// <inheritdoc/>
    public async Task<bool> HasVisibleCreditAsync(Guid personId, Guid profileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var count = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            COUNT_VISIBLE,
            new { PersonId = personId, ProfileId = profileId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return count > 0;
    }

    /// <inheritdoc/>
    public async Task SaveRecordAsync(PersonRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            UPDATE_RECORD,
            new
            {
                Id = record.Id,
                record.Biography,
                BirthDate = record.BirthDate?.ToString(DateFormat, CultureInfo.InvariantCulture),
                DeathDate = record.DeathDate?.ToString(DateFormat, CultureInfo.InvariantCulture),
                record.Birthplace,
                record.MainDepartment,
                ExternalIds = ExternalIdsJson(record.ExternalIds),
                SocialHandles = record.SocialLinks.Count == 0 ? null : string.Join('\n', record.SocialLinks),
                FetchedAt = record.FetchedAt?.ToString("O", CultureInfo.InvariantCulture),
            },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<PersonCredit> Items, int Total)> ListCreditsAsync(Guid personId, Guid profileId, int offset, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var parameters = new { PersonId = personId, ProfileId = profileId, Offset = offset, Limit = limit };
        var total = await connection.ExecuteScalarAsync<long>(new CommandDefinition(COUNT_VISIBLE, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var rows = await connection.QueryAsync<CreditRow>(new CommandDefinition(SELECT_CREDITS, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return ([.. rows.Select(row => new PersonCredit(row.ItemId, row.Title, row.Year, PersonJobs.KindOf(row.CreditKind, row.Job), row.Role, row.Job, row.Department))], (int)total);
    }

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<PersonSearchHit> Items, int Total)> SearchAsync(
        Guid profileId, string? name, int offset, int limit, Guid? personId = null, bool includeTotal = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        var term = string.IsNullOrWhiteSpace(name) ? null : name.Trim()
            .Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
        var parameters = new DynamicParameters(new { ProfileId = profileId, Offset = offset, Limit = limit });
        parameters.Add("PersonId", personId, DbType.Guid);
        parameters.Add("Name", term is null ? null : "%" + term + "%", DbType.String);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var total = includeTotal
            ? await connection.ExecuteScalarAsync<long>(new CommandDefinition(
                $"SELECT count(*) FROM people AS p WHERE {SearchName} AND EXISTS (SELECT 1 {VisibleCredits})",
                parameters, cancellationToken: cancellationToken)).ConfigureAwait(false)
            : 0;
        if (limit == 0 || (includeTotal && offset >= total))
        {
            return ([], checked((int)total));
        }

        var rows = await connection.QueryAsync<PersonSearchRow>(new CommandDefinition(
            $"""
            SELECT p.id AS Id, p.name AS Name, p.portrait_url IS NOT NULL AS HasPortrait, i.id AS ItemId,
                   sample.position AS Ordinal, i.library_id AS LibraryId, l.media_type AS MediaType, i.date_added AS DateAdded
            FROM people AS p
            JOIN credits AS sample ON sample.id = (
                SELECT c.id {VisibleCredits} ORDER BY c.media_item_id, c.position, c.id LIMIT 1
            )
            JOIN media_items AS i ON i.id = sample.media_item_id
            JOIN libraries AS l ON l.id = i.library_id
            WHERE {SearchName}
            ORDER BY p.name COLLATE "und-x-icu", p.id
            LIMIT @Limit OFFSET @Offset
            """,
            parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return ([.. rows.Select(row => new PersonSearchHit(row.Id, row.Name, row.HasPortrait, row.ItemId,
            row.Ordinal, row.LibraryId, Enum.Parse<MediaType>(row.MediaType, ignoreCase: true), row.DateAdded))], checked((int)total));
    }

    private sealed class PersonSearchRow
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool HasPortrait { get; set; }
        public Guid ItemId { get; set; }
        public int Ordinal { get; set; }
        public Guid LibraryId { get; set; }
        public string MediaType { get; set; } = string.Empty;
        public DateTimeOffset DateAdded { get; set; }
    }

    private static PersonRecord ToRecord(Row row) => new(
        row.Id,
        row.Name,
        row.Biography,
        ParseDate(row.BirthDate),
        ParseDate(row.DeathDate),
        row.Birthplace,
        row.MainDepartment,
        ParseExternalIds(row.ExternalIds),
        string.IsNullOrEmpty(row.SocialHandles) ? [] : [.. row.SocialHandles.Split('\n', StringSplitOptions.RemoveEmptyEntries)],
        string.IsNullOrEmpty(row.FetchedAt) ? null : DateTimeOffset.Parse(row.FetchedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal));

    private static DateOnly? ParseDate(string? text) =>
        DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static string ExternalIdsJson(IReadOnlyDictionary<string, string> ids)
    {
        var node = new JsonObject();
        foreach (var (source, value) in ids.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            node[source] = value;
        }

        return node.ToJsonString();
    }

    private static Dictionary<string, string> ParseExternalIds(string? json)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (JsonNode.Parse(json ?? "{}") is JsonObject node)
        {
            foreach (var (source, value) in node)
            {
                if (value is not null)
                {
                    values[source] = value is JsonValue text && text.TryGetValue(out string? asText) ? asText : value.ToJsonString();
                }
            }
        }

        return values;
    }

    private sealed class Row
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? Biography { get; set; }

        public string? BirthDate { get; set; }

        public string? DeathDate { get; set; }

        public string? Birthplace { get; set; }

        public string? MainDepartment { get; set; }

        public string? ExternalIds { get; set; }

        public string? SocialHandles { get; set; }

        public string? FetchedAt { get; set; }
    }

    private sealed class CreditRow
    {
        public Guid ItemId { get; set; }

        public string Title { get; set; } = string.Empty;

        public int? Year { get; set; }

        public string CreditKind { get; set; } = string.Empty;

        public string? Role { get; set; }

        public string? Job { get; set; }

        public string? Department { get; set; }
    }
}
