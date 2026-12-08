// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Core.People;

/// <summary>A visible person and one visible credit that can serve the portrait.</summary>
/// <param name="Id">The person UUID.</param>
/// <param name="Name">The person's display name.</param>
/// <param name="HasPortrait">Whether the person has a stored portrait URL.</param>
/// <param name="ItemId">The visible item used for the portrait URL.</param>
/// <param name="Ordinal">The person's position in that item's credits.</param>
/// <param name="LibraryId">The visible item's library.</param>
/// <param name="MediaType">The visible item's media type.</param>
/// <param name="DateAdded">When the visible item was added.</param>
public sealed record PersonSearchHit(Guid Id, string Name, bool HasPortrait, Guid ItemId, int Ordinal, Guid LibraryId, MediaType MediaType, DateTimeOffset DateAdded);
