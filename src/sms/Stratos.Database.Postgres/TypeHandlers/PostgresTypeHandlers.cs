// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using NpgsqlTypes;

namespace Stratos.Database.Postgres.TypeHandlers;

/// <summary>Teaches Dapper the PostgreSQL column types the schema uses.</summary>
internal static class PostgresTypeHandlers
{
    private static readonly Lock _gate = new();
    private static bool _registered;

    /// <summary>Registers the handlers once per process.</summary>
    public static void Register()
    {
        lock (_gate)
        {
            if (_registered)
            {
                return;
            }

            // Dapper's built-in DateTimeOffset mapping wins over a handler for parameters, so it has to go first.
            SqlMapper.RemoveTypeMap(typeof(DateTimeOffset));
            SqlMapper.RemoveTypeMap(typeof(DateTimeOffset?));
            SqlMapper.AddTypeHandler(new UtcDateTimeOffsetHandler());
            SqlMapper.AddTypeHandler(new ArrayHandler<Guid>(NpgsqlDbType.Uuid));
            SqlMapper.AddTypeHandler(new ArrayHandler<string>(NpgsqlDbType.Text));
            SqlMapper.AddTypeHandler(new ExternalIdsHandler());
            SqlMapper.AddTypeHandler(new DateOnlyHandler());
            _registered = true;
        }
    }
}
