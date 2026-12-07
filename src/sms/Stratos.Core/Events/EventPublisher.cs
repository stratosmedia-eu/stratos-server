// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Events;

/// <summary>
/// Plain dispatcher: asks the service provider for every <see cref="IEventSubscriber{TEvent}"/> of the event
/// type and runs them one after the other, in registration order.
/// </summary>
/// <remarks>
/// A handler that throws is reported to <see cref="IEventFailureLog"/> and the rest still run, because
/// the command that raised the event has already succeeded. This is one of the few places that catches
/// <see cref="Exception"/> (code-style.md): handlers belong to other features and plugins.
/// </remarks>
/// <param name="services">The provider the handlers are resolved from.</param>
/// <param name="failureLog">Where handler failures are recorded.</param>
public sealed class EventPublisher(IServiceProvider services, IEventFailureLog failureLog) : IEventPublisher
{
    /// <inheritdoc/>
    public async Task PublishAsync<TEvent>(TEvent domainEvent, CancellationToken cancellationToken = default)
        where TEvent : IDomainEvent
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var handlers = services.GetService(typeof(IEnumerable<IEventSubscriber<TEvent>>)) as IEnumerable<IEventSubscriber<TEvent>>;
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in handlers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await handler.HandleAsync(domainEvent, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                failureLog.HandlerFailed(domainEvent, handler.GetType(), ex);
            }
        }
    }
}
