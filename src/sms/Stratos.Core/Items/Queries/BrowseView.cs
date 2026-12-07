// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Items.Queries;

/// <summary>A library as a start screen shows it, with what it holds.</summary>
/// <param name="Id">The library.</param>
/// <param name="Name">The library's name.</param>
/// <param name="CreatedAt">When the library was created.</param>
/// <param name="HasMovies">Whether the library holds a movie.</param>
/// <param name="HasSeries">Whether the library holds a series.</param>
/// <param name="Content">What the library's owner says it holds; a Films or Series library has a fixed collection type.</param>
public sealed record BrowseView(Guid Id, string Name, DateTimeOffset CreatedAt, bool HasMovies, bool HasSeries, LibraryContent? Content = null)
{
    /// <summary>Gets the library's media type.</summary>
    public MediaType MediaType { get; init; } = MediaType.Video;
}
