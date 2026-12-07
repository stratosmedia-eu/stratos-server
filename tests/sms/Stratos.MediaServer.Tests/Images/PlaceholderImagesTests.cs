// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Images;
using Stratos.MediaServer.Images;
using Stratos.Sdk;

namespace Stratos.MediaServer.Tests.Images;

/// <summary>The brand v3 item placeholders built into the server (BRD-11.2).</summary>
public sealed class PlaceholderImagesTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies that the size and BlurHash table of <see cref="ItemPlaceholders"/> matches every picture the server carries, so item
    /// lists describe the placeholder they will get.
    /// </summary>
    [Fact]
    public void Describe_EveryPicture_MatchesTheEmbeddedPicture()
    {
        // Arrange
        var processor = new SkiaImageProcessor();

        // Act
        var actual = ItemPlaceholders.AllNames.ToDictionary(
            name => name,
            name => processor.Analyze(BrandPictures.Read($"stratos-placeholder-{name}.png")!).Value);

        // Assert
        actual.Should().BeEquivalentTo(ItemPlaceholders.AllNames.ToDictionary(name => name, name => ItemPlaceholders.Describe(name)!));
    }

    /// <summary>Verifies that a placeholder is rendered at the asked size and format, with an ETag that names the picture and the size.</summary>
    [Fact]
    public async Task Prepare_MovieAt200Wide_RendersWebPWithItsOwnETag()
    {
        // Arrange
        var placeholders = new PlaceholderImages(new SkiaImageProcessor());

        // Act
        var small = placeholders.Prepare("movie", new ImageRequest { MaxWidth = 200 }, acceptsWebP: true).Value;
        var png = placeholders.Prepare("movie", new ImageRequest { MaxWidth = 200 }, acceptsWebP: false).Value;
        await using var stream = (await small.OpenAsync(Cancel)).Value;
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, Cancel);

        // Assert
        small.ContentType.Should().Be("image/webp");
        small.ETag.Should().StartWith("\"ph3-movie-");
        png.ContentType.Should().Be("image/png");
        png.ETag.Should().NotBe(small.ETag);
        SkiaImageProcessorTests.SizeOf(buffer.ToArray()).Should().Be((200, 300));
    }

    /// <summary>Verifies that an unknown picture name is not found.</summary>
    [Fact]
    public void Prepare_UnknownName_IsNotFound()
    {
        // Arrange
        var placeholders = new PlaceholderImages(new SkiaImageProcessor());

        // Act
        var result = placeholders.Prepare("../secrets", new ImageRequest(), acceptsWebP: true);

        // Assert
        result.Error.Should().Be(ImageErrors.NotFound);
    }

    /// <summary>Verifies the rule: only an item with neither a primary image nor a thumb needs the placeholder, and only kinds with a picture.</summary>
    /// <param name="kind">The item's kind.</param>
    /// <param name="roles">The roles of the item's own images, comma-separated.</param>
    /// <param name="expected">The expected picture name, or empty when none is needed.</param>
    [Theory]
    [InlineData("movie", "", "movie")]
    [InlineData("movie", "backdrop,logo", "movie")]
    [InlineData("movie", "primary", "")]
    [InlineData("episode", "thumb", "")]
    [InlineData("episode", "primary", "")]
    [InlineData("episode", "", "episode")]
    [InlineData("book", "", "ebook")]
    [InlineData("comicIssue", "", "comic")]
    [InlineData("photo", "", "")]
    [InlineData("collection", "", "")]
    public void IsNeeded_KindAndRoles_PicksThePlaceholder(string kind, string roles, string expected)
    {
        // Arrange
        var types = roles.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(role => Enum.Parse<ImageType>(role, ignoreCase: true));

        // Act
        var needed = ItemPlaceholders.IsNeeded(ItemKind.Create(kind), types, out var name);

        // Assert
        needed.Should().Be(expected.Length > 0);
        (name ?? string.Empty).Should().Be(expected);
    }

    /// <summary>Verifies that the 16:9 pictures take the thumb role and the others the primary role, and that tags read back.</summary>
    [Fact]
    public void RoleOfAndTags_KnownAndUnknownNames_AreConsistent()
    {
        // Act & Assert
        ItemPlaceholders.RoleOf("episode").Should().Be(ImageType.Thumb);
        ItemPlaceholders.RoleOf("video").Should().Be(ImageType.Thumb);
        ItemPlaceholders.RoleOf("album").Should().Be(ImageType.Primary);
        ItemPlaceholders.RoleOf("movie").Should().Be(ImageType.Primary);
        ItemPlaceholders.TryParseTag(ItemPlaceholders.TagOf("show"), out var name).Should().BeTrue();
        name.Should().Be("show");
        ItemPlaceholders.TryParseTag("ph3-nothing", out _).Should().BeFalse();
        ItemPlaceholders.TryParseTag("0123abcd", out _).Should().BeFalse();
        ItemPlaceholders.TryParseTag(null, out _).Should().BeFalse();
    }
}
