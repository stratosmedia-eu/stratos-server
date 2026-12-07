// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Database.Migrations;

/// <summary>Brings the database schema up to date.</summary>
public interface IMigrationRunner
{
    /// <summary>
    /// Applies every migration that has not run yet: the server's own, then each plugin's.
    /// </summary>
    /// <param name="cancellationToken">Token to cancel the operation between sources.</param>
    /// <returns>The names of the scripts that ran now, in order; empty when the schema was current.</returns>
    /// <exception cref="MigrationFailedException">
    /// Thrown when a script fails. Its transaction is rolled back and nothing after it runs.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Thrown when <paramref name="cancellationToken"/> is canceled.
    /// </exception>
    Task<IReadOnlyList<string>> MigrateAsync(CancellationToken cancellationToken = default);
}
