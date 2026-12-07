// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Stratos.Core.Audit;
using Stratos.MediaServer.Health;

namespace Stratos.MediaServer.Audit;

/// <summary>
/// Signs audit checkpoints while the server runs (AUD-02): checks every minute whether one is due (every
/// <see cref="AuditCheckpointWriter.EveryEntries"/> entries or every hour) and signs one more when the server stops.
/// </summary>
/// <param name="writer">Signs the checkpoints.</param>
/// <param name="time">The clock.</param>
/// <param name="migrations">Tells when the database is ready.</param>
/// <param name="logger">The log; it never receives key material or signatures.</param>
internal sealed partial class AuditCheckpointService(AuditCheckpointWriter writer, TimeProvider time, MigrationState migrations, ILogger<AuditCheckpointService> logger) : BackgroundService
{
    private static readonly TimeSpan _interval = TimeSpan.FromMinutes(1);

    /// <inheritdoc/>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        if (migrations.IsCompleted)
        {
            await TryWriteAsync(onlyWhenDue: false, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(_interval, time, stoppingToken).ConfigureAwait(false);
                if (migrations.IsCompleted)
                {
                    await TryWriteAsync(onlyWhenDue: true, stoppingToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The server is stopping; StopAsync signs the last checkpoint.
        }
    }

    // A failed checkpoint must not stop the server or the schedule: the next minute (or the next start) tries again, and the
    // chain itself is unaffected.
    private async Task TryWriteAsync(bool onlyWhenDue, CancellationToken cancellationToken)
    {
        try
        {
            var checkpoint = onlyWhenDue
                ? await writer.WriteIfDueAsync(cancellationToken).ConfigureAwait(false)
                : await writer.WriteAsync(cancellationToken).ConfigureAwait(false);
            if (checkpoint is not null)
            {
                LogSigned(logger, checkpoint.Seq, checkpoint.KeyId);
            }
        }
        catch (DbException exception)
        {
            LogFailed(logger, exception);
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Debug, Message = "Signed an audit checkpoint at entry {Seq} with key {KeyId}.")]
    private static partial void LogSigned(ILogger logger, long seq, string keyId);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The audit checkpoint could not be written; the next try is in a minute.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
