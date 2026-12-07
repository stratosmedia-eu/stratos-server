// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Events;

/// <summary>
/// A library was created, changed (name, content, roots), or deleted. Whoever keeps a view of the libraries, such as the
/// watcher of their roots, reads them again instead of polling.
/// </summary>
/// <param name="LibraryId">The library.</param>
/// <param name="OccurredAt">When it happened, in UTC.</param>
public sealed record LibraryChanged(Guid LibraryId, DateTimeOffset OccurredAt) : IDomainEvent;
