// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts.Podcasts;

namespace Stratos.Database.Sqlite.Tests.Podcasts;

/// <summary>Runs the podcast store contract (POD-01) against SQLite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class PodcastStoreTests(SqlitePodcastTestDatabase database)
    : PodcastStoreContract(database), IClassFixture<SqlitePodcastTestDatabase>;
