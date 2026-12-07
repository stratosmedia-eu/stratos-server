// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Items;

/// <summary>Runs the video bitrate store contract (ENG-04) against the PostgreSQL provider.</summary>
/// <param name="database">The migrated database of this class.</param>
public sealed class VideoBitrateStoreTests(PostgresTestDatabase database)
    : VideoBitrateStoreContract(database), IClassFixture<PostgresTestDatabase>;
