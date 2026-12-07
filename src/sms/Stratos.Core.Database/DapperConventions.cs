// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;

namespace Stratos.Core.Database;

/// <summary>The Dapper settings every database provider shares.</summary>
public static class DapperConventions
{
    /// <summary>
    /// Maps <c>snake_case</c> columns to PascalCase members (<c>sort_title</c> to <c>SortTitle</c>).
    /// </summary>
    /// <remarks>Dapper keeps this setting process-wide. Calling it again changes nothing.</remarks>
    public static void Apply() => DefaultTypeMap.MatchNamesWithUnderscores = true;
}
