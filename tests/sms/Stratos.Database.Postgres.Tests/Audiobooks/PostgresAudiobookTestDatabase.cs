// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts.Audiobooks;

namespace Stratos.Database.Postgres.Tests.Audiobooks;

/// <summary>A class fixture: one migrated PostgreSQL database with the audiobooks plugin's tables for all tests of one test class.</summary>
/// <param name="fixture">The PostgreSQL fixture shared by the test assembly.</param>
public sealed class PostgresAudiobookTestDatabase(PostgresFixture fixture) : AudiobookTestDatabase(fixture);
