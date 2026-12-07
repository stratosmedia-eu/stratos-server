// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Audit;

namespace Stratos.MediaServer.Audit;

/// <summary>Writes failed audit writes to the server log: the event type and the exception, never the entry.</summary>
/// <param name="logger">The logger to write to.</param>
internal sealed partial class LoggerAuditFailureLog(ILogger<AuditWriter> logger) : IAuditFailureLog
{
    /// <inheritdoc/>
    public void WriteFailed(string eventType, Exception exception)
    {
        LogWriteFailed(logger, exception, eventType);
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "The audit entry {EventType} could not be written; the operation went on.")]
    private static partial void LogWriteFailed(ILogger logger, Exception exception, string eventType);
}
