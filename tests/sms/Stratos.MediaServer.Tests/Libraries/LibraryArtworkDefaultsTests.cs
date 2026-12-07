// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Images;
using Stratos.MediaServer.Libraries;
using Stratos.MediaServer.Tests.Images;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.Tests.Libraries;

/// <summary>The library defaults from the brand v3 pictures (BRD-11.1).</summary>
public sealed class LibraryArtworkDefaultsTests
{
    /// <summary>Verifies that every library picture the defaults name is built into the server.</summary>
    /// <param name="mediaType">The library's media type.</param>
    /// <param name="content">The content of a video library, or <c>null</c>.</param>
    /// <param name="expected">The expected brand file.</param>
    [Theory]
    [InlineData(MediaType.Video, LibraryContent.Films, "stratos-library-movies.png")]
    [InlineData(MediaType.Video, null, "stratos-library-movies.png")]
    [InlineData(MediaType.Video, LibraryContent.Series, "stratos-library-shows.png")]
    [InlineData(MediaType.Music, null, "stratos-library-music.png")]
    [InlineData(MediaType.Audiobook, null, "stratos-library-audiobooks.png")]
    [InlineData(MediaType.Podcast, null, "stratos-library-podcasts.png")]
    [InlineData(MediaType.Ebook, null, "stratos-library-ebooks.png")]
    [InlineData(MediaType.Comic, null, "stratos-library-comics.png")]
    public void BrandPictureOf_MediaType_NamesAnEmbeddedPicture(MediaType mediaType, LibraryContent? content, string expected)
    {
        // Act
        var file = LibraryArtwork.BrandPictureOf(mediaType, content);

        // Assert
        file.Should().Be(expected);
        BrandPictures.Read(file!).Should().NotBeNull();
    }

    /// <summary>Verifies that the defaults come out at the card and icon sizes, and that a home video library keeps the pictogram.</summary>
    [Fact]
    public void DefaultOf_BrandAndFallback_HaveTheirSizes()
    {
        // Act
        var films = LibraryArtwork.DefaultOf(MediaType.Video, LibraryContent.Films, LibraryArtworkKind.Card);
        var filmsIcon = LibraryArtwork.DefaultOf(MediaType.Video, LibraryContent.Films, LibraryArtworkKind.Icon);
        var music = LibraryArtwork.DefaultOf(MediaType.Music, null, LibraryArtworkKind.Card);
        var homeVideos = LibraryArtwork.DefaultOf(MediaType.Video, LibraryContent.HomeVideos, LibraryArtworkKind.Card);

        // Assert
        SkiaImageProcessorTests.SizeOf(films).Should().Be((LibraryArtwork.CardWidth, LibraryArtwork.CardHeight));
        SkiaImageProcessorTests.SizeOf(filmsIcon).Should().Be((LibraryArtwork.IconSide, LibraryArtwork.IconSide));
        SkiaImageProcessorTests.SizeOf(homeVideos).Should().Be((LibraryArtwork.CardWidth, LibraryArtwork.CardHeight));
        LibraryArtwork.BrandPictureOf(MediaType.Video, LibraryContent.HomeVideos).Should().BeNull();
        music.Should().NotEqual(films);
        homeVideos.Should().NotEqual(films);
    }
}
