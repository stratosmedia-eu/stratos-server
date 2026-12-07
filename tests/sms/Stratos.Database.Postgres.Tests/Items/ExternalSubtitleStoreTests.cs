// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Items;

/// <summary>Runs <see cref="ExternalSubtitleStoreContract"/> on Postgres.</summary>
/// <param name="database">The database of the class.</param>
public sealed class ExternalSubtitleStoreTests(PostgresTestDatabase database)
    : ExternalSubtitleStoreContract(database), IClassFixture<PostgresTestDatabase>;
