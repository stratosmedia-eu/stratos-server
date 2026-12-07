// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Collections;

/// <summary>Runs <see cref="CollectionAutomationStoreContract"/> on Sqlite.</summary>
/// <param name="database">The database of the class.</param>
public sealed class CollectionAutomationStoreTests(SqliteTestDatabase database)
    : CollectionAutomationStoreContract(database), IClassFixture<SqliteTestDatabase>;
