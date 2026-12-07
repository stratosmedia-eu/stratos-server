// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Queries;

namespace Stratos.Plugin.Ebooks.Queries;

/// <summary>A visible book and the profile's current reading position.</summary>
/// <param name="Item">The browse item visible to the profile.</param>
/// <param name="Cfi">The EPUB CFI, or <see langword="null"/> for a PDF.</param>
/// <param name="Percentage">The PDF percentage, or <see langword="null"/> for an EPUB.</param>
/// <param name="UpdatedAt">When this reading position was saved.</param>
public sealed record EbookContinueReadingItem(BrowseItem Item, string? Cfi, decimal? Percentage, DateTimeOffset UpdatedAt);
