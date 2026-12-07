// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts.Podcasts;

namespace Stratos.Database.Postgres.Tests.Podcasts;

/// <summary>Runs the podcast store contract (POD-01) against PostgreSQL.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class PodcastStoreTests(PostgresPodcastTestDatabase database)
    : PodcastStoreContract(database), IClassFixture<PostgresPodcastTestDatabase>;
