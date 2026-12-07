// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Libraries;

/// <summary>
/// A media library: a named collection of one media type.
/// </summary>
/// <param name="Id">The library's identifier.</param>
/// <param name="Name">The display name.</param>
/// <param name="MediaType">The media type of everything in the library.</param>
/// <param name="CreatedAt">When the library was created.</param>
/// <param name="UpdatedAt">When the library's settings were last changed.</param>
/// <param name="Roots">
/// Where the library reads its files from. Sent to server admins only; other callers never see
/// server paths.
/// </param>
/// <param name="LastScanAt">When the last scan finished. Omitted when the library was never scanned.</param>
/// <param name="Content">What a video library holds: films, series, or home videos; <c>null</c> for other media types.</param>
/// <param name="OwnerAccountId">The account a home-video library belongs to; <c>null</c> (omitted) for every other library.</param>
/// <param name="CoverUrl">Where the library's card picture is: the custom one, or the default for its media type. Always set by the server.</param>
/// <param name="IconUrl">Where the library's small icon is (the top bar and the side menu). Always set by the server.</param>
public sealed record LibraryDto(
    Guid Id,
    string Name,
    MediaType MediaType,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<LibraryRootDto>? Roots = null,
    DateTimeOffset? LastScanAt = null,
    LibraryContent? Content = null,
    Guid? OwnerAccountId = null,
    string? CoverUrl = null,
    string? IconUrl = null);
