// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Ebooks.Model;

/// <summary>A profile's last reading position in an EPUB or PDF.</summary>
/// <param name="ProfileId">The profile that owns this position.</param>
/// <param name="BookId">The book item.</param>
/// <param name="Cfi">The EPUB Canonical Fragment Identifier, or <see langword="null"/> for a PDF.</param>
/// <param name="Percentage">The PDF position from 0 to 100, or <see langword="null"/> for an EPUB.</param>
/// <param name="UpdatedAt">When this position was last written, in UTC.</param>
public sealed record EbookReadingProgress(
    Guid ProfileId,
    Guid BookId,
    string? Cfi,
    decimal? Percentage,
    DateTimeOffset UpdatedAt);
