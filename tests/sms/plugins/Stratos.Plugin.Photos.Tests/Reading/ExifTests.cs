// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Photos.Reading;

namespace Stratos.Plugin.Photos.Tests.Reading;

/// <summary>Tests for <see cref="ExifLocator"/> and <see cref="ExifReader"/>: JPEG and HEIC, damaged and hostile blocks.</summary>
public sealed class ExifTests
{
    /// <summary>Verifies that a JPEG's EXIF gives the date taken in UTC, the camera, orientation, size, and place.</summary>
    [Fact]
    public void Read_Jpeg_ReadsEverything()
    {
        // Act
        var metadata = ExifReader.Read(ExifLocator.Find(new MemoryStream(TestPhotos.Jpeg(TestPhotos.Exif()))));

        // Assert
        metadata.TakenAt.Should().Be(new DateTimeOffset(2024, 7, 14, 16, 5, 9, TimeSpan.Zero));
        metadata.TakenAtHasOffset.Should().BeTrue();
        metadata.Make.Should().Be("Apple");
        metadata.Model.Should().Be("iPhone 15 Pro");
        metadata.Orientation.Should().Be(6);
        metadata.Width.Should().Be(4032);
        metadata.Height.Should().Be(3024);
        metadata.Latitude.Should().BeApproximately(45.8137, 0.0001);
        metadata.Longitude.Should().BeApproximately(15.978, 0.0001);
    }

    /// <summary>Verifies that a HEIC's EXIF item is found through its meta box, and its thumbnail read.</summary>
    [Fact]
    public void Find_Heic_ReadsExifAndThumbnail()
    {
        // Arrange
        var file = TestPhotos.Heic(TestPhotos.Exif(offset: null, withGps: false));

        // Act
        var exif = ExifLocator.Find(new MemoryStream(file));
        var metadata = ExifReader.Read(exif);

        // Assert
        metadata.TakenAt.Should().Be(new DateTimeOffset(2024, 7, 14, 18, 5, 9, TimeSpan.Zero));
        metadata.TakenAtHasOffset.Should().BeFalse("without OffsetTimeOriginal the camera's local time is kept as it is");
        metadata.Latitude.Should().BeNull();
        ExifReader.ReadThumbnail(exif).Should().Equal(TestPhotos.ThumbnailJpeg);
    }

    /// <summary>Verifies that files without EXIF, and damaged or hostile blocks, give nothing and never throw.</summary>
    [Fact]
    public void Read_DamagedOrForeign_GivesNothing()
    {
        // Arrange
        var good = TestPhotos.Exif();
        var truncated = good[..40];
        var cyclic = (byte[])good.Clone();
        var nextAt = 8 + 2 + (cyclic[8] * 12);
        cyclic[nextAt] = 8; // IFD0's "next IFD" points back at IFD0 itself
        cyclic[nextAt + 1] = cyclic[nextAt + 2] = cyclic[nextAt + 3] = 0;
        var random = new byte[4096];
        new Random(7).NextBytes(random);

        // Act + Assert
        ExifLocator.Find(new MemoryStream([0xFF, 0xD8, 0xFF, 0xDA, 0, 2])).Should().BeNull();
        ExifLocator.Find(new MemoryStream("GIF89a........"u8.ToArray())).Should().BeNull();
        ExifLocator.Find(new MemoryStream([.. "\0\0\0\x18ftypheic"u8.ToArray(), .. new byte[16]])).Should().BeNull();
        ExifReader.Read(truncated).TakenAt.Should().BeNull();
        ExifReader.Read(random).Should().Be(PhotoMetadata.Empty);
        ExifReader.Read(cyclic).Make.Should().Be("Apple");
        ExifReader.ReadThumbnail(cyclic).Should().BeNull();
        ExifReader.ReadThumbnail(truncated).Should().BeNull();
        for (var length = 0; length < good.Length; length += 7)
        {
            var act = () => ExifReader.Read(good.AsSpan(0, length));
            act.Should().NotThrow();
        }
    }

    /// <summary>Verifies the date formats and offsets.</summary>
    /// <param name="value">DateTimeOriginal.</param>
    /// <param name="offset">OffsetTimeOriginal, or empty.</param>
    /// <param name="expectedUtc">The expected UTC time as ISO text, or empty for none.</param>
    [Theory]
    [InlineData("2024:07:14 18:05:09", "+02:00", "2024-07-14T16:05:09")]
    [InlineData("2024:07:14 18:05:09", "-05:30", "2024-07-14T23:35:09")]
    [InlineData("2024:07:14 18:05:09", "", "2024-07-14T18:05:09")]
    [InlineData("0000:00:00 00:00:00", "", "")]
    [InlineData("2024-07-14 18:05:09", "", "")]
    public void ParseDate_Values_AreReadAsUtc(string value, string offset, string expectedUtc)
    {
        // Act
        var (date, _) = ExifReader.ParseDate(value, offset.Length == 0 ? null : offset);

        // Assert
        if (expectedUtc.Length == 0)
        {
            date.Should().BeNull();
        }
        else
        {
            date.Should().Be(DateTimeOffset.Parse(expectedUtc + "Z", System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
