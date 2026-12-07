// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Core.Events;

/// <summary>An item was deleted. It no longer exists, so only its identity is carried.</summary>
/// <param name="ItemId">The identifier the item had.</param>
/// <param name="LibraryId">The identifier of the library it belonged to.</param>
/// <param name="Kind">What the item was.</param>
/// <param name="OccurredAt">When it happened, in UTC.</param>
public sealed record ItemRemoved(Guid ItemId, Guid LibraryId, ItemKind Kind, DateTimeOffset OccurredAt) : IDomainEvent;
