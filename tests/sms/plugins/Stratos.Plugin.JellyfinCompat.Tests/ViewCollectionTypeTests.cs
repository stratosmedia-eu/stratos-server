// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Queries;
using Stratos.Plugin.JellyfinCompat.Browsing;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.JellyfinCompat.Tests;

/// <summary>The collection type of a library view: the owner's setting when there is one, what the library holds otherwise (GAPS #50).</summary>
public sealed class ViewCollectionTypeTests
{
    private static readonly DateTimeOffset _created = new(2026, 10, 16, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies the collection type of every combination of setting and holdings.</summary>
    /// <param name="content">What the library's owner says it holds.</param>
    /// <param name="hasMovies">Whether the library holds a movie.</param>
    /// <param name="hasSeries">Whether the library holds a series.</param>
    /// <param name="expected">The collection type.</param>
    [Theory]
    [InlineData(LibraryContent.Films, false, false, "movies")]
    [InlineData(LibraryContent.Series, true, false, "tvshows")]
    [InlineData(LibraryContent.Series, false, false, "tvshows")]
    [InlineData(LibraryContent.Films, true, true, "movies")]
    [InlineData(LibraryContent.Series, true, true, "tvshows")]
    public void MapView_Content_DecidesTheCollectionType(LibraryContent content, bool hasMovies, bool hasSeries, string expected)
    {
        // Arrange
        var mapper = new BaseItemMapper("server");
        var view = new BrowseView(Guid.CreateVersion7(), "Library", _created, hasMovies, hasSeries, content);

        // Act
        var dto = mapper.MapView(view);

        // Assert
        dto.CollectionType.Should().Be(expected);
    }
}
