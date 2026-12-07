// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;

namespace Stratos.Core.Database;

/// <summary>
/// Opens connections to the server's database. The active database provider implements it
/// (DECISIONS.md D-15), so nothing here names a specific database.
/// </summary>
public interface IDbConnectionFactory
{
    /// <summary>Opens a connection. The caller disposes it, which returns it to the provider's pool.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>An open connection.</returns>
    /// <exception cref="DbException">Thrown when the database cannot be reached.</exception>
    /// <exception cref="OperationCanceledException">
    /// Thrown when <paramref name="cancellationToken"/> is canceled.
    /// </exception>
    Task<DbConnection> CreateConnectionAsync(CancellationToken cancellationToken = default);
}
