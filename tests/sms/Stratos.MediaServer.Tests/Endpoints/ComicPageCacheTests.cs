// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Images;
using Stratos.MediaServer.Endpoints;

namespace Stratos.MediaServer.Tests.Endpoints;

/// <summary>Exercises the width bucket rounding and size-limited eviction of rendered comic pages.</summary>
public sealed class ComicPageCacheTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-comic-cache-{Guid.NewGuid():N}");

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies that the width buckets match the fixed specification.</summary>
    [Fact]
    public void WidthBuckets_ValuesAndOrder_MatchesSpecification()
    {
        ComicPageCache.WidthBuckets.Should().Equal(320, 480, 720, 1080, 1440, 2160);
    }

    /// <summary>Verifies that the default max cache bytes is exactly 512 MB.</summary>
    [Fact]
    public void MaxCacheBytes_Matches512Mb()
    {
        ComicPageCache.MaxCacheBytes.Should().Be(512L * 1024 * 1024);
    }

    /// <summary>Verifies that requesting null width returns null (original size).</summary>
    [Fact]
    public void BucketWidth_Null_ReturnsNull()
    {
        ComicPageCache.BucketWidth(null).Should().BeNull();
    }

    /// <summary>Verifies that widths below or equal to 320 round up to the first bucket (320).</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    [InlineData(319)]
    [InlineData(320)]
    public void BucketWidth_BelowOrEqualToLowestBucket_Returns320(int inputWidth)
    {
        ComicPageCache.BucketWidth(inputWidth).Should().Be(320);
    }

    /// <summary>Verifies that exact bucket values return themselves.</summary>
    [Theory]
    [InlineData(320)]
    [InlineData(480)]
    [InlineData(720)]
    [InlineData(1080)]
    [InlineData(1440)]
    [InlineData(2160)]
    public void BucketWidth_ExactBuckets_ReturnsSameBucket(int bucket)
    {
        ComicPageCache.BucketWidth(bucket).Should().Be(bucket);
    }

    /// <summary>Verifies that widths between buckets round up to the next bucket.</summary>
    [Theory]
    [InlineData(321, 480)]
    [InlineData(479, 480)]
    [InlineData(481, 720)]
    [InlineData(719, 720)]
    [InlineData(721, 1080)]
    [InlineData(1079, 1080)]
    [InlineData(1081, 1440)]
    [InlineData(1439, 1440)]
    [InlineData(1441, 2160)]
    [InlineData(2159, 2160)]
    public void BucketWidth_BetweenBuckets_RoundsUpToNextBucket(int inputWidth, int expectedBucket)
    {
        ComicPageCache.BucketWidth(inputWidth).Should().Be(expectedBucket);
    }

    /// <summary>Verifies that widths above the highest bucket (2160) clamp to ImageRequest.MaxSide (4096).</summary>
    [Theory]
    [InlineData(2161)]
    [InlineData(3000)]
    [InlineData(4096)]
    [InlineData(5000)]
    [InlineData(int.MaxValue)]
    public void BucketWidth_AboveHighestBucket_ClampsToMaxSide(int inputWidth)
    {
        ComicPageCache.BucketWidth(inputWidth).Should().Be(ImageRequest.MaxSide);
    }

    /// <summary>Verifies the least recently written pages are deleted first until the total is within the limit.</summary>
    [Fact]
    public void Trim_OverLimit_DeletesOldestPagesFirst()
    {
        // Arrange
        var item = Path.Combine(_folder, "item");
        Directory.CreateDirectory(item);
        var now = new DateTime(2026, 10, 25, 12, 0, 0, DateTimeKind.Utc);
        var oldest = WritePage(item, "a", 100, now.AddHours(-3));
        var middle = WritePage(item, "b", 100, now.AddHours(-2));
        var newest = WritePage(item, "c", 100, now.AddHours(-1));

        // Act
        var deleted = ComicPageCache.Trim(_folder, maxBytes: 150);

        // Assert
        deleted.Should().Be(2);
        File.Exists(oldest).Should().BeFalse();
        File.Exists(middle).Should().BeFalse();
        File.Exists(newest).Should().BeTrue();
    }

    /// <summary>Verifies a cache that is within its limit, or missing, deletes nothing.</summary>
    [Fact]
    public void Trim_WithinLimitOrMissingFolder_DeletesNothing()
    {
        // Arrange
        var item = Path.Combine(_folder, "item");
        Directory.CreateDirectory(item);
        var page = WritePage(item, "a", 100, new DateTime(2026, 10, 25, 12, 0, 0, DateTimeKind.Utc));

        // Act
        var within = ComicPageCache.Trim(_folder, maxBytes: 100);
        var missing = ComicPageCache.Trim(Path.Combine(_folder, "absent"), maxBytes: 0);

        // Assert
        within.Should().Be(0);
        missing.Should().Be(0);
        File.Exists(page).Should().BeTrue();
    }

    /// <summary>Verifies that cache total equal to the 512 MB limit is untouched.</summary>
    [Fact]
    public void Trim_Exact512MbLimit_DeletesNothing()
    {
        // Arrange
        var item = Path.Combine(_folder, "item");
        Directory.CreateDirectory(item);
        var now = new DateTime(2026, 10, 25, 12, 0, 0, DateTimeKind.Utc);
        var halfLimit = ComicPageCache.MaxCacheBytes / 2;
        var page1 = WritePage(item, "p1", halfLimit, now.AddMinutes(-5));
        var page2 = WritePage(item, "p2", halfLimit, now);

        // Act
        var deleted = ComicPageCache.Trim(_folder, maxBytes: ComicPageCache.MaxCacheBytes);

        // Assert
        deleted.Should().Be(0);
        File.Exists(page1).Should().BeTrue();
        File.Exists(page2).Should().BeTrue();
    }

    /// <summary>Verifies that exceeding the 512 MB limit by even 1 byte trims the oldest file.</summary>
    [Fact]
    public void Trim_512MbPlusOneByte_DeletesOldestFile()
    {
        // Arrange
        var item = Path.Combine(_folder, "item");
        Directory.CreateDirectory(item);
        var now = new DateTime(2026, 10, 25, 12, 0, 0, DateTimeKind.Utc);
        var oldest = WritePage(item, "oldest", 2, now.AddHours(-1));
        var newest = WritePage(item, "newest", ComicPageCache.MaxCacheBytes - 1, now);

        // Act
        var deleted = ComicPageCache.Trim(_folder, maxBytes: ComicPageCache.MaxCacheBytes);

        // Assert
        deleted.Should().Be(1);
        File.Exists(oldest).Should().BeFalse();
        File.Exists(newest).Should().BeTrue();
    }

    /// <summary>Verifies that being under the 512 MB limit by 1 byte deletes nothing.</summary>
    [Fact]
    public void Trim_512MbMinusOneByte_DeletesNothing()
    {
        // Arrange
        var item = Path.Combine(_folder, "item");
        Directory.CreateDirectory(item);
        var now = new DateTime(2026, 10, 25, 12, 0, 0, DateTimeKind.Utc);
        var page = WritePage(item, "page", ComicPageCache.MaxCacheBytes - 1, now);

        // Act
        var deleted = ComicPageCache.Trim(_folder, maxBytes: ComicPageCache.MaxCacheBytes);

        // Assert
        deleted.Should().Be(0);
        File.Exists(page).Should().BeTrue();
    }

    /// <summary>Verifies that eviction walks across multiple item subdirectories and deletes oldest writes first.</summary>
    [Fact]
    public void Trim_MultipleSubdirectories_EvictsGloballyByLeastRecentWrite()
    {
        // Arrange
        var item1 = Path.Combine(_folder, "item1");
        var item2 = Path.Combine(_folder, "item2");
        Directory.CreateDirectory(item1);
        Directory.CreateDirectory(item2);
        var now = new DateTime(2026, 10, 25, 12, 0, 0, DateTimeKind.Utc);

        var oldest1 = WritePage(item1, "1", 100, now.AddHours(-4));
        var secondOldest2 = WritePage(item2, "2", 100, now.AddHours(-3));
        var thirdOldest1 = WritePage(item1, "3", 100, now.AddHours(-2));
        var newest2 = WritePage(item2, "4", 100, now.AddHours(-1));

        // Act: maxBytes 250 means total 400 must drop to <= 250 -> 2 files deleted
        var deleted = ComicPageCache.Trim(_folder, maxBytes: 250);

        // Assert
        deleted.Should().Be(2);
        File.Exists(oldest1).Should().BeFalse();
        File.Exists(secondOldest2).Should().BeFalse();
        File.Exists(thirdOldest1).Should().BeTrue();
        File.Exists(newest2).Should().BeTrue();
    }

    /// <summary>Verifies that files not matching the comic page pattern are ignored.</summary>
    [Fact]
    public void Trim_IgnoresNonComicFiles()
    {
        // Arrange
        var item = Path.Combine(_folder, "item");
        Directory.CreateDirectory(item);
        var now = new DateTime(2026, 10, 25, 12, 0, 0, DateTimeKind.Utc);

        var comic = WritePage(item, "page", 100, now);
        var otherWebp = Path.Combine(item, "other.webp");
        File.WriteAllBytes(otherWebp, new byte[1000]);
        var nonWebp = Path.Combine(item, "comic-cover.jpg");
        File.WriteAllBytes(nonWebp, new byte[1000]);

        // Act: maxBytes 50 should delete the 100-byte comic page, but ignore other files
        var deleted = ComicPageCache.Trim(_folder, maxBytes: 50);

        // Assert
        deleted.Should().Be(1);
        File.Exists(comic).Should().BeFalse();
        File.Exists(otherWebp).Should().BeTrue();
        File.Exists(nonWebp).Should().BeTrue();
    }

    private static string WritePage(string folder, string name, long size, DateTime writtenAt)
    {
        var path = Path.Combine(folder, $"comic-{name}.webp");
        using (var fs = File.Create(path))
        {
            fs.SetLength(size);
        }

        File.SetLastWriteTimeUtc(path, writtenAt);
        return path;
    }
}
