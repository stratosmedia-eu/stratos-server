// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.ProfileRatings;

namespace Stratos.Database.Postgres.ProfileRatings;

/// <summary>The Postgres implementation of <see cref="IProfileRatingRepository"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class ProfileRatingRepository(IDbConnectionFactory db) : IProfileRatingRepository
{
    /// <inheritdoc/>
    public async Task SetAsync(Guid profileId, Guid mediaItemId, int halves, DateTimeOffset ratedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO profile_ratings (profile_id, media_item_id, stars, rated_at)
            VALUES (@ProfileId, @MediaItemId, @Stars, @RatedAt)
            ON CONFLICT (profile_id, media_item_id) DO UPDATE SET stars = excluded.stars, rated_at = excluded.rated_at
            """,
            new { ProfileId = profileId, MediaItemId = mediaItemId, Stars = halves, RatedAt = ratedAt },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<int?> GetAsync(Guid profileId, Guid mediaItemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(
            "SELECT stars FROM profile_ratings WHERE profile_id = @ProfileId AND media_item_id = @MediaItemId",
            new { ProfileId = profileId, MediaItemId = mediaItemId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> RemoveAsync(Guid profileId, Guid mediaItemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var removed = await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM profile_ratings WHERE profile_id = @ProfileId AND media_item_id = @MediaItemId",
            new { ProfileId = profileId, MediaItemId = mediaItemId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return removed > 0;
    }
}
