// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Events;

/// <summary>Delivers a domain event to every registered handler of its type, in this process.</summary>
public interface IEventPublisher
{
    /// <summary>Publishes an event.</summary>
    /// <typeparam name="TEvent">The event type. Handlers are found by this static type.</typeparam>
    /// <param name="domainEvent">The event that happened.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when all handlers have run. A handler that fails does not fail it.</returns>
    /// <exception cref="OperationCanceledException">
    /// Thrown when <paramref name="cancellationToken"/> is canceled.
    /// </exception>
    Task PublishAsync<TEvent>(TEvent domainEvent, CancellationToken cancellationToken = default)
        where TEvent : IDomainEvent;
}
