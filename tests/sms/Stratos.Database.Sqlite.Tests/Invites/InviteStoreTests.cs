// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Invites;

/// <summary>Runs the InviteStore contract (PROF-01) against SQLite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class InviteStoreTests(SqliteTestDatabase database)
    : InviteStoreContract(database), IClassFixture<SqliteTestDatabase>;
