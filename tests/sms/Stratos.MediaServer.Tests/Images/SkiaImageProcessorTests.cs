// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using SkiaSharp;
using Stratos.Core.Items.Images;
using Stratos.MediaServer.Images;

namespace Stratos.MediaServer.Tests.Images;

/// <summary>The Skia image processor (VID-04.1, 04.2): sizes, resizing rules, formats, BlurHash, and refusals.</summary>
public sealed class SkiaImageProcessorTests
{
    private readonly SkiaImageProcessor _processor = new();

    /// <summary>Makes a picture whose left half is red and right half blue, so its BlurHash is not flat.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="format">The encoding.</param>
    /// <returns>The encoded picture.</returns>
    internal static byte[] Picture(int width, int height, SKEncodedImageFormat format = SKEncodedImageFormat.Jpeg)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            using var red = new SKPaint { Color = SKColors.Red };
            using var blue = new SKPaint { Color = SKColors.Blue };
            canvas.DrawRect(0, 0, width / 2f, height, red);
            canvas.DrawRect(width / 2f, 0, width / 2f, height, blue);
        }

        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(format, 90).ToArray();
    }

    /// <summary>Reads the size of an encoded picture.</summary>
    /// <param name="data">The picture.</param>
    /// <returns>Width and height.</returns>
    internal static (int Width, int Height) SizeOf(byte[] data)
    {
        using var bitmap = SKBitmap.Decode(data);
        return (bitmap.Width, bitmap.Height);
    }

    /// <summary>Verifies that analyzing a picture gives its real size and a BlurHash of the length its components need.</summary>
    [Fact]
    public void Analyze_Poster_ReturnsSizeAndBlurHash()
    {
        // Arrange
        var poster = Picture(600, 900);

        // Act
        var result = _processor.Analyze(poster);

        // Assert
        result.IsSuccess.Should().BeTrue();
        (result.Value.Width, result.Value.Height).Should().Be((600, 900));
        result.Value.BlurHash.Should().HaveLength(4 + 2 * 3 * 4, "a portrait has 3 x 4 components: 1 + 1 + 2 + 2 * (3 * 4 - 1) characters");
    }

    /// <summary>Verifies that bytes that are no picture are refused instead of throwing.</summary>
    [Fact]
    public void Analyze_NotAPicture_IsUnreadable()
    {
        // Arrange
        var junk = "this is not an image"u8.ToArray();

        // Act
        var result = _processor.Analyze(junk);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(ImageErrors.Unreadable);
    }

    /// <summary>Verifies the sizes the rules give: fit never enlarges and keeps the proportions; fill covers the box exactly.</summary>
    /// <param name="maxWidth">The maximum width, or 0 for none.</param>
    /// <param name="maxHeight">The maximum height, or 0 for none.</param>
    /// <param name="fillWidth">The fill width, or 0 for none.</param>
    /// <param name="fillHeight">The fill height, or 0 for none.</param>
    /// <param name="expectedWidth">The expected output width.</param>
    /// <param name="expectedHeight">The expected output height.</param>
    [Theory]
    [InlineData(200, 0, 0, 0, 200, 300)]
    [InlineData(0, 150, 0, 0, 100, 150)]
    [InlineData(400, 300, 0, 0, 200, 300)]
    [InlineData(5000, 0, 0, 0, 600, 900)]
    [InlineData(0, 0, 300, 300, 300, 300)]
    [InlineData(0, 0, 300, 0, 300, 450)]
    [InlineData(0, 0, 1200, 1200, 600, 600)]
    public void Plan_PortraitPoster_FollowsTheRules(int maxWidth, int maxHeight, int fillWidth, int fillHeight, int expectedWidth, int expectedHeight)
    {
        // Arrange
        var request = new ImageRequest
        {
            MaxWidth = maxWidth == 0 ? null : maxWidth,
            MaxHeight = maxHeight == 0 ? null : maxHeight,
            FillWidth = fillWidth == 0 ? null : fillWidth,
            FillHeight = fillHeight == 0 ? null : fillHeight,
        };

        // Act
        var plan = SkiaImageProcessor.Plan(600, 900, request);

        // Assert
        (plan.Width, plan.Height).Should().Be((expectedWidth, expectedHeight));
    }

    /// <summary>Verifies that rendering writes a picture of the planned size in the asked format.</summary>
    /// <param name="format">The output format.</param>
    /// <param name="signature">The first bytes every file of that format starts with.</param>
    [Theory]
    [InlineData(ImageFormat.Jpeg, new byte[] { 0xFF, 0xD8 })]
    [InlineData(ImageFormat.Png, new byte[] { 0x89, 0x50, 0x4E, 0x47 })]
    [InlineData(ImageFormat.WebP, new byte[] { 0x52, 0x49, 0x46, 0x46 })]
    public void Render_FitToWidth_WritesTheFormatAtTheSize(ImageFormat format, byte[] signature)
    {
        // Arrange
        var poster = Picture(600, 900);

        // Act
        var result = _processor.Render(poster, new ImageRequest { MaxWidth = 200 }, format);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Take(signature.Length).Should().Equal(signature);
        SizeOf(result.Value).Should().Be((200, 300));
    }

    /// <summary>Verifies that a fill with both sides cuts a landscape picture to the box instead of squeezing it.</summary>
    [Fact]
    public void Render_FillSquareFromLandscape_CropsToTheBox()
    {
        // Arrange
        var backdrop = Picture(1600, 900);

        // Act
        var result = _processor.Render(backdrop, new ImageRequest { FillWidth = 300, FillHeight = 300 }, ImageFormat.Jpeg);

        // Assert
        SizeOf(result.Value).Should().Be((300, 300));
    }
}
