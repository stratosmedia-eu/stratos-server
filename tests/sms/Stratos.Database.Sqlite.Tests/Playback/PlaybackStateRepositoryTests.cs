// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Playback;

/// <summary>Runs the PlaybackStateRepository contract (DB-05) against SQLite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class PlaybackStateRepositoryTests(SqliteTestDatabase database)
    : PlaybackStateRepositoryContract(database), IClassFixture<SqliteTestDatabase>;
