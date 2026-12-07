// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.Intro;

/// <summary>Removes retained fingerprint WAV diagnostics after seven days.</summary>
/// <param name="server">The server cache location.</param>
/// <param name="time">The clock used for pruning and scheduling.</param>
/// <param name="logger">Records cleanup failures.</param>
internal sealed partial class FailedAudioPruner(IOptions<StratosOptions> server, TimeProvider time, ILogger<FailedAudioPruner> logger) : BackgroundService
{
    private static readonly TimeSpan _retention = TimeSpan.FromDays(7);
    private static readonly TimeSpan _interval = TimeSpan.FromHours(1);

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval, time);
        do
        {
            try
            {
                Prune(server.Value.CacheDir, time.GetUtcNow());
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                LogPruneFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    /// <summary>Deletes WAV diagnostics at least seven days old, without traversing subdirectories or touching other cache files.</summary>
    /// <param name="cacheDirectory">The configured server cache directory.</param>
    /// <param name="now">The current UTC time.</param>
    /// <returns>The number of files removed.</returns>
    internal static int Prune(string cacheDirectory, DateTimeOffset now)
    {
        var directory = Path.Combine(cacheDirectory, "intro", "failed-audio");
        if (!Directory.Exists(directory)) return 0;

        var cutoff = now.Subtract(_retention).UtcDateTime;
        var removed = 0;
        foreach (var file in Directory.EnumerateFiles(directory, "*.wav", SearchOption.TopDirectoryOnly))
        {
            if (File.GetLastWriteTimeUtc(file) > cutoff) continue;
            File.Delete(file);
            removed++;
        }

        return removed;
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Failed fingerprint audio cleanup could not complete.")]
    private static partial void LogPruneFailed(ILogger logger, Exception exception);
}
