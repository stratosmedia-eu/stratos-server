// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Collections;

/// <summary>One title in a collection. Its position is its place in <see cref="Collection.Items"/>.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="IsAutomatic">Whether automation put it there (COLL-02) rather than a person.</param>
/// <param name="DateAdded">When it was added.</param>
public sealed record CollectionItem(Guid ItemId, bool IsAutomatic, DateTimeOffset DateAdded);
