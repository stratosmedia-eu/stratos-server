// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Migration.Plex;

/// <summary>The expected failures of the Plex import.</summary>
public static class PlexImportErrors
{
    /// <summary>Gets the error for a file that is missing or is not a SQLite database.</summary>
    public static Error DatabaseUnreadable { get; } = Error.Validation("plexImport.databaseUnreadable", "The Plex database file could not be opened as a read-only SQLite database.");

    /// <summary>Creates the error for a database that lacks tables or columns the reader needs.</summary>
    /// <param name="missing">The missing items, as <c>table.column</c>.</param>
    /// <returns>The error.</returns>
    public static Error SchemaUnknown(IReadOnlyList<string> missing) =>
        Error.Unprocessable("plexImport.schemaUnknown", "This does not look like a Plex library database; missing: " + string.Join(", ", missing));

    /// <summary>Creates the error for a mapping file that cannot be used.</summary>
    /// <param name="detail">What is wrong with it.</param>
    /// <returns>The error.</returns>
    public static Error MappingInvalid(string detail) => Error.Validation("plexImport.mappingInvalid", "The mapping file is not usable: " + detail);
}
