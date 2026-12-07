// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Collections;

/// <summary>A title a person removed by hand from an automatic collection; automation never adds it back (COLL-02).</summary>
/// <param name="ItemId">The item.</param>
/// <param name="DateExcluded">When it was removed.</param>
public sealed record CollectionExclusion(Guid ItemId, DateTimeOffset DateExcluded);
