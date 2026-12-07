// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Core.Subtitles;

namespace Stratos.Database.Postgres.Subtitles;

/// <summary>The Postgres implementation of <see cref="IExternalSubtitleStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class ExternalSubtitleStore(IDbConnectionFactory db) : IExternalSubtitleStore
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<ExternalSubtitle>> ListAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<ExternalSubtitleRow>(new CommandDefinition(
            $"SELECT {ExternalSubtitleRow.Columns} FROM subtitle_files WHERE media_item_id = @ItemId ORDER BY path COLLATE \"C\"",
            new { ItemId = itemId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToEntity())];
    }

    /// <inheritdoc/>
    public async Task ReplaceAsync(Guid itemId, IReadOnlyList<ExternalSubtitle> subtitles, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subtitles);
        if (subtitles.Any(subtitle => subtitle.ItemId != itemId))
        {
            throw new ArgumentException("Every subtitle must belong to the item.", nameof(subtitles));
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM subtitle_files WHERE media_item_id = @ItemId", new { ItemId = itemId }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (subtitles.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                $"INSERT INTO subtitle_files ({ExternalSubtitleRow.Columns}) VALUES (@MediaItemId, @Path, @Codec, @Language, @Title, @IsForced, @IsHearingImpaired, @IsDefault, @SizeBytes, @ModifiedAt)",
                subtitles.Select(ExternalSubtitleRow.From).ToArray(),
                transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }
}
