// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Comics;

/// <summary>
/// The page list of one comic issue, as <c>GET /api/v1/items/{id}/pages</c> returns it.
/// </summary>
/// <param name="ItemId">The issue's item.</param>
/// <param name="PageCount">The number of pages in the issue.</param>
/// <param name="Pages">The pages, in reading order.</param>
public sealed record ComicPageManifestDto(Guid ItemId, int PageCount, IReadOnlyList<ComicPageDto> Pages);

/// <summary>
/// One page of a comic issue, as the page list describes it.
/// </summary>
/// <param name="Page">The page number, from 1.</param>
/// <param name="SizeBytes">The size of the page image in the archive, in bytes.</param>
/// <param name="IsDoublePage">Whether the page is a two-page spread.</param>
/// <param name="Type">The page's kind (for example <c>Story</c> or <c>FrontCover</c>).</param>
/// <param name="Width">The page image's width in pixels, or <c>null</c> when unknown.</param>
/// <param name="Height">The page image's height in pixels, or <c>null</c> when unknown.</param>
public sealed record ComicPageDto(int Page, long SizeBytes, bool IsDoublePage, string Type, int? Width = null, int? Height = null);

/// <summary>
/// The profile's last page in one comic issue, as <c>GET</c> and <c>PUT .../comic-progress</c> return it.
/// </summary>
/// <param name="Page">The page last read, from 1.</param>
/// <param name="PageCount">The issue's page count when the position was saved.</param>
/// <param name="UpdatedAt">When the position was saved, in UTC.</param>
public sealed record ComicReadingProgressDto(int Page, int PageCount, DateTimeOffset UpdatedAt);

/// <summary>
/// The body of <c>PUT /api/v1/items/{id}/comic-progress</c>: the page the profile reached.
/// </summary>
/// <param name="Page">The page last read, from 1.</param>
/// <param name="PageCount">The issue's page count, so that the page can be checked against it.</param>
public sealed record SaveComicProgressRequest(int Page, int PageCount);
