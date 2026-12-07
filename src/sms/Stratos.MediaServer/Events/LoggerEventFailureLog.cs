// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;

namespace Stratos.MediaServer.Events;

/// <summary>Writes domain event handler failures to the server log.</summary>
/// <remarks>
/// Only the event type is logged, not the event itself: events can carry file paths and titles, and the
/// exception already says what went wrong.
/// </remarks>
/// <param name="logger">The logger to write to.</param>
internal sealed partial class LoggerEventFailureLog(ILogger<EventPublisher> logger) : IEventFailureLog
{
    /// <inheritdoc/>
    public void HandlerFailed(IDomainEvent domainEvent, Type handlerType, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        ArgumentNullException.ThrowIfNull(handlerType);

        LogHandlerFailed(logger, exception, handlerType.FullName ?? handlerType.Name, domainEvent.GetType().Name);
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Event subscriber {Subscriber} failed while handling {Event}.")]
    private static partial void LogHandlerFailed(ILogger logger, Exception exception, string subscriber, string @event);
}
