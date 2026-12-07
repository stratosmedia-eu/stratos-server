// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Ebooks;

/// <summary>
/// The profile's reading position in one book, as <c>GET</c> and <c>PUT /api/v1/items/{id}/ebook-progress</c> return it.
/// </summary>
/// <param name="UpdatedAt">When the position was saved, in UTC.</param>
/// <param name="Percentage">How far through the book, from 0 to 100 with two decimals; 100 is finished.</param>
/// <param name="Cfi">The EPUB position as a CFI, or <c>null</c> for a PDF.</param>
public sealed record EbookReadingProgressDto(DateTimeOffset UpdatedAt, decimal? Percentage = null, string? Cfi = null);

/// <summary>
/// The body of <c>PUT /api/v1/items/{id}/ebook-progress</c>. An EPUB sends a CFI and a percentage; a PDF a percentage only.
/// </summary>
/// <param name="Cfi">The EPUB position as a CFI; <c>null</c> for a PDF.</param>
/// <param name="Percentage">How far through the book, from 0 to 100 with no more than two decimals.</param>
public sealed record SaveEbookProgressRequest(string? Cfi = null, decimal? Percentage = null);
