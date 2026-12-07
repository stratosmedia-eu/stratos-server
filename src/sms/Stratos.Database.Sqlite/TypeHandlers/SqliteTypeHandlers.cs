// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;

namespace Stratos.Database.Sqlite.TypeHandlers;

/// <summary>Teaches Dapper how this provider stores the types SQLite has no column type for (README.md).</summary>
internal static class SqliteTypeHandlers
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

            // Dapper's built-in mappings win over a handler for parameters, so they have to go first.
            SqlMapper.RemoveTypeMap(typeof(Guid));
            SqlMapper.RemoveTypeMap(typeof(Guid?));
            SqlMapper.RemoveTypeMap(typeof(DateTimeOffset));
            SqlMapper.RemoveTypeMap(typeof(DateTimeOffset?));
            SqlMapper.AddTypeHandler(new GuidHandler());
            SqlMapper.AddTypeHandler(new UtcDateTimeOffsetHandler());
            SqlMapper.AddTypeHandler(new JsonArrayHandler<Guid>());
            SqlMapper.AddTypeHandler(new JsonArrayHandler<string>());
            SqlMapper.AddTypeHandler(new ExternalIdsHandler());
            SqlMapper.AddTypeHandler(new DateOnlyHandler());
            _registered = true;
        }
    }
}
