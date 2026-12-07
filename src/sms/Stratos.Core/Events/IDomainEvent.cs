// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Events;

/// <summary>Something that happened in the domain, named in the past tense (<c>ItemAdded</c>).</summary>
public interface IDomainEvent
{
    /// <summary>Gets the time the event happened, in UTC.</summary>
    DateTimeOffset OccurredAt { get; }
}
