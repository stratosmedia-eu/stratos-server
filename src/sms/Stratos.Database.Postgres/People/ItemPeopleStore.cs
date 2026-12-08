// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;
using Stratos.Core.Database;
using Stratos.Core.People;
using Stratos.Sdk.Items;

namespace Stratos.Database.Postgres.People;

/// <summary>The PostgreSQL implementation of <see cref="IItemPeopleStore"/>: people are stored once, credits link them to items (VID-08.2a).</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class ItemPeopleStore(IDbConnectionFactory db) : IItemPeopleStore
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<ItemPerson>> ListAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<Row>(new CommandDefinition(
            "SELECT c.media_item_id AS ItemId, c.position AS Ordinal, c.kind AS CreditKind, c.job AS Job, p.id AS PersonId, p.name AS Name, c.character AS Role, (p.external_ids ->> 'tmdb')::bigint AS SourceId, p.portrait_url AS ImageUrl, c.department AS Department FROM credits AS c JOIN people AS p ON p.id = c.person_id WHERE c.media_item_id = @ItemId ORDER BY c.position",
            new { ItemId = itemId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => new ItemPerson(row.ItemId, row.Ordinal, PersonJobs.KindOf(row.CreditKind, row.Job), row.Name, row.Role, row.SourceId, row.ImageUrl, row.Job, row.Department)
        {
            PersonId = row.PersonId,
        })];
    }

    /// <inheritdoc/>
    public async Task ReplaceAsync(Guid itemId, IReadOnlyList<ItemPerson> people, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(people);
        if (people.Any(person => person.ItemId != itemId))
        {
            throw new ArgumentException("Every person must belong to the item.", nameof(people));
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM credits WHERE media_item_id = @ItemId", new { ItemId = itemId }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        foreach (var person in people)
        {
            var personId = await FindOrAddPersonAsync(connection, transaction, person, cancellationToken).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO credits (id, person_id, media_item_id, kind, position, character, job, department) VALUES (@Id, @PersonId, @ItemId, @Kind, @Position, @Character, @Job, @Department)",
                new
                {
                    Id = Guid.CreateVersion7(),
                    PersonId = personId,
                    ItemId = itemId,
                    Kind = person.Kind == PersonKind.Actor ? "cast" : "crew",
                    Position = person.Ordinal,
                    Character = person.Kind == PersonKind.Actor ? person.Role : null,
                    Job = PersonJobs.JobOf(person),
                    Department = person.Department,
                },
                transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Finds the stored person of a credit (by TMDb id, or by name when it has none), or stores a new one.</summary>
    private static async Task<Guid> FindOrAddPersonAsync(DbConnection connection, DbTransaction transaction, ItemPerson person, CancellationToken cancellationToken)
    {
        var found = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            "SELECT id FROM people WHERE (CAST(@Tmdb AS bigint) IS NOT NULL AND (external_ids ->> 'tmdb')::bigint = CAST(@Tmdb AS bigint)) OR (CAST(@Tmdb AS bigint) IS NULL AND external_ids ->> 'tmdb' IS NULL AND name = @Name) LIMIT 1",
            new { Tmdb = person.SourceId, person.Name },
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (found is { } existingId)
        {
            if (person.ImageUrl is not null)
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    "UPDATE people SET portrait_url = @ImageUrl WHERE id = @Id",
                    new { Id = existingId, person.ImageUrl },
                    transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
            }

            return existingId;
        }

        var id = Guid.CreateVersion7();
        var externalIds = person.SourceId is { } tmdb ? "{\"tmdb\":" + tmdb.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}" : "{}";
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO people (id, name, portrait_url, external_ids) VALUES (@Id, @Name, @ImageUrl, CAST(@ExternalIds AS jsonb))",
            new { Id = id, person.Name, person.ImageUrl, ExternalIds = externalIds },
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return id;
    }

    private sealed class Row
    {
        public Guid ItemId { get; set; }

        public Guid PersonId { get; set; }

        public int Ordinal { get; set; }

        public string CreditKind { get; set; } = string.Empty;

        public string? Job { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? Role { get; set; }

        public long? SourceId { get; set; }

        public string? ImageUrl { get; set; }

        public string? Department { get; set; }
    }
}
