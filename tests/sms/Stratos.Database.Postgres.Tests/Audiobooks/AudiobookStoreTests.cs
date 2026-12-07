// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts.Audiobooks;

namespace Stratos.Database.Postgres.Tests.Audiobooks;

/// <summary>Runs the audiobook store contract (ABK-01) against PostgreSQL.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class AudiobookStoreTests(PostgresAudiobookTestDatabase database)
    : AudiobookStoreContract(database), IClassFixture<PostgresAudiobookTestDatabase>;
