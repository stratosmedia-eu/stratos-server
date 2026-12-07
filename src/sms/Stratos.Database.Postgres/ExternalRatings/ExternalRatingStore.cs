// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.ExternalRatings;

namespace Stratos.Database.Postgres.ExternalRatings;

/// <summary>The Postgres implementation of <see cref="IExternalRatingStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class ExternalRatingStore(IDbConnectionFactory db) : IExternalRatingStore
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<ExternalRating>> ListAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<Row>(new CommandDefinition(
            "SELECT source AS Source, value AS Value, scale AS Scale, vote_count AS VoteCount FROM media_item_ratings_external WHERE media_item_id = @ItemId ORDER BY source",
            new { ItemId = itemId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => ToRating(itemId, row))];
    }

    /// <inheritdoc/>
    public async Task ReplaceAsync(Guid itemId, IReadOnlyList<ExternalRating> ratings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ratings);
        if (ratings.Any(rating => rating.ItemId != itemId))
        {
            throw new ArgumentException("Every rating must belong to the item.", nameof(ratings));
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM media_item_ratings_external WHERE media_item_id = @ItemId", new { ItemId = itemId }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (ratings.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO media_item_ratings_external (media_item_id, source, value, scale, vote_count) VALUES (@ItemId, @Source, @Value, @Scale, @VoteCount)",
                ratings.Select(rating => new Row
                {
                    ItemId = rating.ItemId,
                    Source = ExternalRatingSources.ToText(rating.Source),
                    Value = rating.Value,
                    Scale = rating.Scale,
                    VoteCount = rating.VoteCount,
                }),
                transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static ExternalRating ToRating(Guid itemId, Row row)
    {
        if (!ExternalRatingSources.TryParse(row.Source, out var source))
        {
            throw new InvalidDataException($"'{row.Source}' is not a stored external rating source.");
        }

        var rating = ExternalRating.Create(itemId, source, row.Value, row.Scale, row.VoteCount);
        return rating.IsSuccess ? rating.Value : throw new InvalidDataException("A stored external rating fails its validation.");
    }

    private sealed class Row
    {
        public Guid ItemId { get; set; }

        public string Source { get; set; } = string.Empty;

        public double Value { get; set; }

        public double Scale { get; set; }

        public int? VoteCount { get; set; }
    }
}
