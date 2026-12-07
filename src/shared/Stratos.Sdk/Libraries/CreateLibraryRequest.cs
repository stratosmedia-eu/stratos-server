// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Libraries;

/// <summary>
/// The body of <c>POST /api/v1/libraries</c>: creates a library. Server admins only.
/// </summary>
/// <param name="Name">The display name. Unique on the server.</param>
/// <param name="MediaType">The media type of the library. It cannot be changed later.</param>
/// <param name="Roots">Where the library reads its files from. At least one.</param>
/// <param name="Content">
/// What a video library holds: <c>films</c>, <c>series</c>, or <c>homeVideos</c>. Required for video libraries and
/// omitted for other media types.
/// </param>
/// <param name="OwnerAccountId">
/// For <c>homeVideos</c> only: the account whose private library it is (only its profiles see it until it shares it).
/// Omitted, the account of the server admin who creates it. Must be omitted for any other content.
/// </param>
public sealed record CreateLibraryRequest(
    string Name,
    MediaType MediaType,
    IReadOnlyList<LibraryRootDto> Roots,
    LibraryContent? Content = null,
    Guid? OwnerAccountId = null);
