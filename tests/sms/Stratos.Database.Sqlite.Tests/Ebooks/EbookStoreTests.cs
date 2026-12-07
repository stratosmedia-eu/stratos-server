// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts.Ebooks;

namespace Stratos.Database.Sqlite.Tests.Ebooks;

/// <summary>Runs the ebook store contract (EBK-01) against SQLite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class EbookStoreTests(SqliteEbookTestDatabase database)
    : EbookStoreContract(database), IClassFixture<SqliteEbookTestDatabase>;
