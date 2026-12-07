// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Core.Events;

/// <summary>A stored item changed (metadata, path, or streams).</summary>
/// <param name="ItemId">The identifier of the item.</param>
/// <param name="LibraryId">The identifier of the library it belongs to.</param>
/// <param name="Kind">What the item is.</param>
/// <param name="OccurredAt">When it happened, in UTC.</param>
public sealed record ItemUpdated(Guid ItemId, Guid LibraryId, ItemKind Kind, DateTimeOffset OccurredAt) : IDomainEvent;
