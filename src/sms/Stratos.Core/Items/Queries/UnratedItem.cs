// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Core.Items.Queries;

/// <summary>An item without a usable normalized content rating, for the admin's ratings backfill list.</summary>
/// <param name="Id">The item identifier.</param>
/// <param name="Title">The display title.</param>
/// <param name="Kind">The item's kind.</param>
/// <param name="LibraryId">The library the item belongs to.</param>
/// <param name="MediaType">The library's media type.</param>
public sealed record UnratedItem(Guid Id, string Title, ItemKind Kind, Guid LibraryId, MediaType MediaType);
