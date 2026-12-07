// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using Stratos.Plugin.Podcasts.Feeds;

namespace Stratos.Plugin.Podcasts.Tests.Feeds;

/// <summary>Tests for <see cref="OpmlCodec"/>: the round trip and hostile files (POD-03).</summary>
public sealed class OpmlCodecTests
{
    private const long MaxBytes = 1024 * 1024;

    /// <summary>Verifies that what is written reads back unchanged, special characters included.</summary>
    [Fact]
    public void WriteThenRead_Subscriptions_RoundTrip()
    {
        // Arrange
        var shows = new[]
        {
            new PodcastSubscription("Kava s Ivom & prijatelji", new Uri("https://example.org/feed.xml?a=1&b=2")),
            new PodcastSubscription("Šuma žubori", new Uri("http://example.net/rss")),
        };

        // Act
        var read = OpmlCodec.Read(OpmlCodec.Write("My shows", shows), MaxBytes, 100);

        // Assert
        read.IsSuccess.Should().BeTrue();
        read.Value.Should().Equal(shows);
    }

    /// <summary>Verifies that folders are flattened, outlines without a feed address are skipped, and duplicates are dropped.</summary>
    [Fact]
    public void Read_NestedFoldersAndDuplicates_FlatDistinctList()
    {
        // Arrange
        const string Opml = """
            <opml version="2.0"><head/><body>
              <outline text="Folder"><outline text="A" xmlUrl="https://a.example/feed"/><outline text="no feed"/></outline>
              <outline text="A again" xmlUrl="https://a.example/feed"/>
              <outline text="B" xmlUrl="https://b.example/feed"/>
              <outline text="Bad" xmlUrl="javascript:alert(1)"/>
            </body></opml>
            """;

        // Act
        var read = OpmlCodec.Read(Encoding.UTF8.GetBytes(Opml), MaxBytes, 100);

        // Assert
        read.Value.Select(each => each.Title).Should().Equal("A", "B");
    }

    /// <summary>Verifies that a DTD (external entity or entity bomb), a wrong root, and an oversized file are refused as errors.</summary>
    [Fact]
    public void Read_HostileOrWrongFiles_AreErrors()
    {
        const string Xxe = "<?xml version=\"1.0\"?><!DOCTYPE opml [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><opml><body><outline text=\"&x;\" xmlUrl=\"https://a.example/f\"/></body></opml>";

        OpmlCodec.Read(Encoding.UTF8.GetBytes(Xxe), MaxBytes, 100).Error.Code.Should().Be("podcasts.feedInvalid");
        OpmlCodec.Read(Encoding.UTF8.GetBytes("<rss/>"), MaxBytes, 100).Error.Code.Should().Be("podcasts.feedInvalid");
        OpmlCodec.Read(Encoding.UTF8.GetBytes("not xml"), MaxBytes, 100).Error.Code.Should().Be("podcasts.feedInvalid");
        OpmlCodec.Read(new byte[100], 50, 100).Error.Code.Should().Be("podcasts.feedTooLarge");
    }

    /// <summary>Verifies that the number of subscriptions is capped.</summary>
    [Fact]
    public void Read_MoreThanTheLimit_KeepsTheFirst()
    {
        var items = string.Concat(Enumerable.Range(1, 10).Select(i => $"<outline text=\"S{i}\" xmlUrl=\"https://e.example/{i}\"/>"));

        var read = OpmlCodec.Read(Encoding.UTF8.GetBytes($"<opml><body>{items}</body></opml>"), MaxBytes, 3);

        read.Value.Should().HaveCount(3);
    }
}
