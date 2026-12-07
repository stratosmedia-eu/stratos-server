// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Jobs;

/// <summary>Runs the JobScheduleStore contract (TRK-05) against SQLite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class JobScheduleStoreTests(SqliteTestDatabase database)
    : JobScheduleStoreContract(database), IClassFixture<SqliteTestDatabase>;
