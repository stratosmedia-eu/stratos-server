// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Events;

/// <summary>
/// Records a handler failure. Core has no logging package; the host implements this with its logger (HOST-01).
/// </summary>
public interface IEventFailureLog
{
    /// <summary>Records that a handler threw.</summary>
    /// <param name="domainEvent">The event that was being handled.</param>
    /// <param name="handlerType">The type of the handler that failed.</param>
    /// <param name="exception">What the handler threw.</param>
    void HandlerFailed(IDomainEvent domainEvent, Type handlerType, Exception exception);
}
