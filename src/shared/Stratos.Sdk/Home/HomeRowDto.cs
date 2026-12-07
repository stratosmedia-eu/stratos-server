// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Home;

/// <summary>
/// One row of the home screen: what it is and where its items are. The server decides which rows exist and in which order,
/// so every client shows the same home (PROG-02.3).
/// </summary>
/// <param name="Kind">What the row shows; the client picks its heading from this.</param>
/// <param name="Path">The API path that lists the row's items as <c>MediaItemSummaryDto</c> (a GET with an optional <c>limit</c>).</param>
/// <param name="LibraryId">The library of a <see cref="HomeRowKind.RecentlyAdded"/> row; omitted for the others.</param>
/// <param name="Title">The name of that library, for the heading; omitted for the others.</param>
public sealed record HomeRowDto(HomeRowKind Kind, string Path, Guid? LibraryId = null, string? Title = null);
