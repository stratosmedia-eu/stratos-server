// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Migrations;

/// <summary>Runs the checkpoint key migration contract (PQ-04) against PostgreSQL.</summary>
/// <param name="postgres">The PostgreSQL server shared by the test assembly.</param>
public sealed class CheckpointKeySchemaTests(PostgresFixture postgres) : CheckpointKeySchemaContract(postgres);
