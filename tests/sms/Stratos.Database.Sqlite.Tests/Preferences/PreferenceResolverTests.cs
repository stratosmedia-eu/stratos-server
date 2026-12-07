// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Preferences;

/// <summary>Runs the PreferenceResolver contract (SETTINGS-01) against Sqlite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class PreferenceResolverTests(SqliteTestDatabase database)
    : PreferenceResolverContract(database), IClassFixture<SqliteTestDatabase>;
