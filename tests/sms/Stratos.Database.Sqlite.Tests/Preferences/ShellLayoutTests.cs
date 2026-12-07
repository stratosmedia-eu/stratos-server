// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Preferences;

/// <summary>Runs the ShellLayout contract (S7020) against Sqlite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ShellLayoutTests(SqliteTestDatabase database)
    : ShellLayoutContract(database), IClassFixture<SqliteTestDatabase>;
