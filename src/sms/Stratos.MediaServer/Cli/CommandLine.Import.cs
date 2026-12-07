// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Migration.Plex;
using Stratos.Database.Sqlite.Migration;

namespace Stratos.MediaServer.Cli;

/// <summary>The import commands (MIG-01.2).</summary>
internal static partial class CommandLine
{
    private static Func<WebApplication, CancellationToken, Task<int>> ImportPlexDryRunAsync(string databaseFile, string? mappingFile, TextWriter output, TextWriter error) => async (app, cancellationToken) =>
    {
        var mapping = PlexImportMapping.None;
        if (mappingFile is not null)
        {
            if (!File.Exists(mappingFile))
            {
                await error.WriteLineAsync("The mapping file does not exist.").ConfigureAwait(false);
                return 1;
            }

            var parsed = PlexImportMappingParser.Parse(await File.ReadAllTextAsync(mappingFile, cancellationToken).ConfigureAwait(false));
            if (parsed.IsFailure)
            {
                await error.WriteLineAsync(parsed.Error.Message).ConfigureAwait(false);
                return 1;
            }

            mapping = parsed.Value;
        }

        var dryRun = new PlexDryRun(new PlexSqliteSnapshotReader(), app.Services.GetRequiredService<IImportTargetQueries>());
        var report = await dryRun.RunAsync(databaseFile, mapping, cancellationToken).ConfigureAwait(false);
        if (report.IsFailure)
        {
            await error.WriteLineAsync(report.Error.Message).ConfigureAwait(false);
            return 1;
        }

        await output.WriteAsync(report.Value.ToText()).ConfigureAwait(false);
        return 0;
    };
}
