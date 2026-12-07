// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Preferences;

/// <summary>Runs the ShellMenu contract (CLI-UI-10) against Postgres.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ShellMenuTests(PostgresTestDatabase database)
    : ShellMenuContract(database), IClassFixture<PostgresTestDatabase>;
