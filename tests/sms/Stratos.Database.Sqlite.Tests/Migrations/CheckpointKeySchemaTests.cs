// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Migrations;

/// <summary>Runs the checkpoint key migration contract (PQ-04) against SQLite.</summary>
/// <param name="sqlite">The fixture shared by the test assembly.</param>
public sealed class CheckpointKeySchemaTests(SqliteFixture sqlite) : CheckpointKeySchemaContract(sqlite);
