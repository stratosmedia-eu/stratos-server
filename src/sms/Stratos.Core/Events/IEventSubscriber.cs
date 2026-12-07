// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Events;

/// <summary>Reacts to one kind of domain event. Register implementations with DI; every one of them runs (the "handler" of the task card; named subscriber because the .NET analyzer reserves names ending in EventHandler).</summary>
/// <typeparam name="TEvent">The event this handler reacts to.</typeparam>
public interface IEventSubscriber<in TEvent>
    where TEvent : IDomainEvent
{
    /// <summary>Handles an event.</summary>
    /// <param name="domainEvent">The event that happened.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the handler is done.</returns>
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken = default);
}
