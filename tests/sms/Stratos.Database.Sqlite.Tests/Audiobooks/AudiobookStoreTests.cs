// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts.Audiobooks;

namespace Stratos.Database.Sqlite.Tests.Audiobooks;

/// <summary>Runs the audiobook store contract (ABK-01) against SQLite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class AudiobookStoreTests(SqliteAudiobookTestDatabase database)
    : AudiobookStoreContract(database), IClassFixture<SqliteAudiobookTestDatabase>;
