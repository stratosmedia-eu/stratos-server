// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database;

namespace Stratos.Database.Postgres;

/// <summary>The PostgreSQL database provider, as the host selects it (DECISIONS.md D-15).</summary>
public static class PostgresDatabase
{
    /// <summary>The value of <c>Database:Provider</c> that selects PostgreSQL.</summary>
    public const string ProviderName = "postgres";

    /// <summary>Gets the registration to pass to <c>AddStratosDatabase</c>.</summary>
    public static DatabaseProviderRegistration Provider { get; } =
        new(ProviderName, services => services.AddStratosPostgres());
}
