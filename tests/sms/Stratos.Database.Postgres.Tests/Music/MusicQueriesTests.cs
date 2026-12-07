// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts.Music;

namespace Stratos.Database.Postgres.Tests.Music;

/// <summary>Runs the music queries and playlist store contract (MUS-07) against PostgreSQL.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class MusicQueriesTests(PostgresMusicTestDatabase database)
    : MusicQueriesContract(database), IClassFixture<PostgresMusicTestDatabase>;
