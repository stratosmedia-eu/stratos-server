// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Database.Migrations;

/// <summary>
/// Thrown when a migration script fails. The script's transaction was rolled back and no later script ran,
/// so the server must not start on this database.
/// </summary>
public sealed class MigrationFailedException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="MigrationFailedException"/> class.</summary>
    /// <param name="source">The name of the migration source whose script failed.</param>
    /// <param name="script">The name of the failing script, or <c>null</c> when the failure was not in a script.</param>
    /// <param name="innerException">The error the database or DbUp reported.</param>
    public MigrationFailedException(string source, string? script, Exception innerException)
        : base($"Migration of '{source}' failed{(script is null ? string.Empty : $" in script '{script}'")}: {innerException.Message}", innerException)
    {
        SourceName = source;
        Script = script;
    }

    /// <summary>Gets the name of the migration source whose script failed.</summary>
    public string SourceName { get; }

    /// <summary>Gets the name of the failing script, or <c>null</c> when the failure was not in a script.</summary>
    public string? Script { get; }
}
