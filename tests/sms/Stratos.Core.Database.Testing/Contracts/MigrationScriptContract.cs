// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>Checks a provider's embedded migration scripts against the migration rules, without a database.</summary>
/// <param name="database">The provider's assembly fixture.</param>
public abstract partial class MigrationScriptContract(DatabaseFixture database)
{
    /// <summary>Verifies that the provider embeds the scripts of the initial schema.</summary>
    [Fact]
    public void GetMigrationNames_Provider_EmbedsTheInitialSchema()
    {
        // Act
        var names = database.GetMigrationNames();

        // Assert
        names.Should().StartWith(
        [
            "0001_create_libraries.sql",
            "0002_create_media_items.sql",
            "0003_create_media_streams.sql",
            "0004_create_accounts_profiles.sql",
            "0005_create_playback_states.sql",
            "0006_create_refresh_tokens.sql",
            "0007_create_server_settings.sql",
        ]);
    }

    /// <summary>Verifies that every script is named <c>NNNN_description.sql</c> in lower snake case.</summary>
    [Fact]
    public void GetMigrationNames_AllScripts_FollowTheNamingRule()
    {
        // Act
        var names = database.GetMigrationNames();

        // Assert
        names.Should().OnlyContain(name => ScriptName().IsMatch(name));
    }

    /// <summary>Verifies that the script numbers run from 0001 upwards without a gap or a duplicate.</summary>
    [Fact]
    public void GetMigrationNames_AllScripts_AreNumberedWithoutGaps()
    {
        // Act
        var numbers = database.GetMigrationNames()
            .Select(name => int.Parse(name.AsSpan(0, 4), CultureInfo.InvariantCulture))
            .ToArray();

        // Assert
        numbers.Should().Equal(Enumerable.Range(1, numbers.Length));
    }

    /// <summary>Verifies that every script starts with the licence header (code-style.md).</summary>
    [Fact]
    public void ReadMigration_AllScripts_StartWithTheLicenceHeader()
    {
        // Act
        var headers = database.GetMigrationNames()
            .Select(name => database.ReadMigration(name).Split('\n').Take(2).Select(line => line.TrimEnd('\r')).ToArray());

        // Assert
        headers.Should().OnlyContain(lines =>
            lines[0] == "-- SPDX-License-Identifier: AGPL-3.0-only"
            && lines[1] == "-- Copyright (c) Stratos Contributors. See LICENSE in the project root.");
    }

    /// <summary>
    /// Verifies that no script controls the transaction itself or lets the database make up keys and times:
    /// the runner wraps each script in a transaction, and IDs and timestamps come from the server (D-09).
    /// </summary>
    [Fact]
    public void ReadMigration_AllScripts_LeaveTransactionsKeysAndClockToTheServer()
    {
        // Act
        var offending = database.GetMigrationNames()
            .SelectMany(name => database.ReadMigration(name).Split('\n')
                .Where(line => !line.TrimStart().StartsWith("--", StringComparison.Ordinal))
                .Where(line => Forbidden().IsMatch(line) && !TriggerBody().IsMatch(line))
                .Select(line => $"{name}: {line.Trim()}"))
            .ToArray();

        // Assert
        offending.Should().BeEmpty();
    }

    // The line that opens a trigger's body (SQLite) or a PL/pgSQL function's body (PostgreSQL): its BEGIN is not
    // transaction control.
    [GeneratedRegex(@"^\s*(CREATE TRIGGER\b.*\bBEGIN|CREATE (OR REPLACE )?FUNCTION\b.*\$\$ BEGIN)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex TriggerBody();

    [GeneratedRegex(@"^\d{4}_[a-z0-9]+(_[a-z0-9]+)*\.sql$")]
    private static partial Regex ScriptName();

    // The second half lists what SQLite offers for the same things.
    [GeneratedRegex(
        @"\b(BEGIN|COMMIT|ROLLBACK|gen_random_uuid|uuidv7|clock_timestamp|CURRENT_TIMESTAMP|CURRENT_DATE|CURRENT_TIME|AUTOINCREMENT|randomblob|strftime|julianday|unixepoch)\b|\b(now|datetime|random)\s*\(",
        RegexOptions.IgnoreCase)]
    private static partial Regex Forbidden();
}
