// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Preferences;

/// <summary>Runs the subtitle style contract (SUB-05.3) against Postgres.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class SubtitleStyleTests(PostgresTestDatabase database)
    : SubtitleStyleContract(database), IClassFixture<PostgresTestDatabase>;
