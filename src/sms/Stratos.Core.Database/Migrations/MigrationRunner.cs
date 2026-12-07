// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using DbUp.Engine;
using DbUp.Engine.Output;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Stratos.Core.Database.Migrations;

/// <summary>
/// Applies the forward-only SQL migrations of the active provider, then those of each plugin, with DbUp.
/// Each script runs in its own transaction; a journal table per source records what ran, so running twice
/// does nothing the second time.
/// </summary>
/// <param name="provider">The active database provider.</param>
/// <param name="pluginSources">The plugins' migration sources, registered by the host.</param>
/// <param name="options">The database options that hold the connection string.</param>
/// <param name="logger">The logger for progress and failures.</param>
/// <param name="coreOverride">Another host's own migrations in place of the server's; <c>null</c> for the server.</param>
public sealed partial class MigrationRunner(
    IMigrationProvider provider,
    IEnumerable<MigrationSource> pluginSources,
    IOptions<DatabaseOptions> options,
    ILogger<MigrationRunner> logger,
    CoreMigrationOverride? coreOverride = null) : IMigrationRunner
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> MigrateAsync(CancellationToken cancellationToken = default)
    {
        var applied = new List<string>();
        foreach (var source in pluginSources.Prepend(coreOverride?.ForProvider(provider.Name) ?? provider.Core))
        {
            cancellationToken.ThrowIfCancellationRequested();
            applied.AddRange(await Task.Run(() => Apply(source), cancellationToken).ConfigureAwait(false));
        }

        return applied;
    }

    private string[] Apply(MigrationSource source)
    {
        var prefix = source.ResourcePrefix;
        var engine = provider.CreateEngineBuilder(options.Value.ConnectionString, source.JournalTable)
            .WithScriptsEmbeddedInAssembly(
                source.Assembly,
                name => name.StartsWith(prefix, StringComparison.Ordinal) && name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
            .WithTransactionPerScript()
            .LogTo(new LoggerUpgradeLog(logger))
            .Build();

        DatabaseUpgradeResult result;
        try
        {
            result = engine.PerformUpgrade();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // DbUp reports most failures in the result; this covers a database it cannot reach at all.
            throw new MigrationFailedException(source.Name, null, exception);
        }

        if (!result.Successful)
        {
            throw new MigrationFailedException(source.Name, result.ErrorScript?.Name, result.Error);
        }

        var applied = result.Scripts.Select(script => script.Name).ToArray();
        if (applied.Any(name => name.EndsWith("0048_remove_mixed_library_content.sql", StringComparison.Ordinal)))
        {
            LogMixedLibraryContentMigration(logger);
        }

        return applied;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Migrated legacy Mixed library content to Films (migration 0048).")]
    private static partial void LogMixedLibraryContentMigration(ILogger logger);

    private sealed partial class LoggerUpgradeLog(ILogger logger) : IUpgradeLog
    {
        public void LogTrace(string format, params object[] args) => Write(LogLevel.Trace, null, format, args);

        public void LogDebug(string format, params object[] args) => Write(LogLevel.Debug, null, format, args);

        public void LogInformation(string format, params object[] args) => Write(LogLevel.Information, null, format, args);

        public void LogWarning(string format, params object[] args) => Write(LogLevel.Warning, null, format, args);

        public void LogError(string format, params object[] args) => Write(LogLevel.Error, null, format, args);

        public void LogError(Exception ex, string format, params object[] args) => Write(LogLevel.Error, ex, format, args);

        private void Write(LogLevel level, Exception? exception, string format, object[] args)
        {
            if (logger.IsEnabled(level))
            {
                var message = string.Format(CultureInfo.InvariantCulture, format, args);
                Log(logger, level, exception, message);
            }
        }

        [LoggerMessage(Message = "{Message}")]
        private static partial void Log(ILogger logger, LogLevel level, Exception? exception, string message);
    }
}
