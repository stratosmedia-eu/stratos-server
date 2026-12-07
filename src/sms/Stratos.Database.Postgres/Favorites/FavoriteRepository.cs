// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Favorites;

namespace Stratos.Database.Postgres.Favorites;

/// <summary>The Postgres implementation of <see cref="IFavoriteRepository"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class FavoriteRepository(IDbConnectionFactory db) : IFavoriteRepository
{
    /// <inheritdoc/>
    public async Task AddAsync(Guid profileId, Guid mediaItemId, DateTimeOffset markedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO profile_favorites (profile_id, media_item_id, created_at)
            VALUES (@ProfileId, @MediaItemId, @MarkedAt)
            ON CONFLICT (profile_id, media_item_id) DO NOTHING
            """,
            new { ProfileId = profileId, MediaItemId = mediaItemId, MarkedAt = markedAt },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> RemoveAsync(Guid profileId, Guid mediaItemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var removed = await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM profile_favorites WHERE profile_id = @ProfileId AND media_item_id = @MediaItemId",
            new { ProfileId = profileId, MediaItemId = mediaItemId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return removed > 0;
    }
}
