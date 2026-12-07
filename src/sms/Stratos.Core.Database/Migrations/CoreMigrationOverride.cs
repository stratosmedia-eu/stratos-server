// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Database.Migrations;

/// <summary>
/// Replaces the server's own migrations with another host's. The relay (SMRS) shares the provider projects for
/// connections and the migration engine, but its database has a schema of its own, not the server's (RFED-03.2).
/// </summary>
/// <param name="ForProvider">
/// Gets the migration source for the provider with the given <see cref="IMigrationProvider.Name"/>
/// (<c>sqlite</c> or <c>postgres</c>).
/// </param>
public sealed record CoreMigrationOverride(Func<string, MigrationSource> ForProvider);
