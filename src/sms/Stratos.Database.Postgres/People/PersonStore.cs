// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json.Nodes;
using Dapper;
using Stratos.Core.Database;
using Stratos.Core.People;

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
