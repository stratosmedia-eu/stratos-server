// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Access;
using Stratos.Core.Database;

namespace Stratos.Database.Postgres.Access;

/// <summary>The PostgreSQL implementation of <see cref="IContentAccessPolicy"/>, on the same filter as the item queries.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class ContentAccessPolicy(IDbConnectionFactory db) : IContentAccessPolicy
{
    /// <inheritdoc/>
    public async Task<bool> CanSeeItemAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT EXISTS (SELECT 1 FROM media_items AS i WHERE i.id = @ItemId AND " + Visibility.Item + ")",
            new { ProfileId = profileId, ItemId = itemId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> CanSeeLibraryAsync(Guid profileId, Guid libraryId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT EXISTS (SELECT 1 FROM libraries AS l WHERE l.id = @LibraryId AND " + Visibility.Library + ")",
            new { ProfileId = profileId, LibraryId = libraryId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> CanEveryAccountSeeLibraryAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            """
            SELECT EXISTS (
                SELECT 1 FROM libraries AS l
                WHERE l.id = @LibraryId
                  AND l.content IS DISTINCT FROM 'homeVideos'
                  AND NOT EXISTS (
                      SELECT 1 FROM accounts AS a
                      WHERE NOT a.all_libraries
                        AND NOT EXISTS (SELECT 1 FROM account_libraries AS granted WHERE granted.account_id = a.id AND granted.library_id = l.id)))
            """,
            new { LibraryId = libraryId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }
}
