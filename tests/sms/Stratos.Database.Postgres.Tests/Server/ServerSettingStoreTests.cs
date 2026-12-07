// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Server;

/// <summary>Runs the server setting store contract on PostgreSQL.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ServerSettingStoreTests(PostgresTestDatabase database)
    : ServerSettingStoreContract(database), IClassFixture<PostgresTestDatabase>;
