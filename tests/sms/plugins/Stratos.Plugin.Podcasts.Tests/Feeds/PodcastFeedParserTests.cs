// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using Stratos.Plugin.Podcasts.Feeds;
using Stratos.Plugin.Podcasts.Model;

namespace Stratos.Plugin.Podcasts.Tests.Feeds;

/// <summary>Tests for <see cref="PodcastFeedParser"/>: RSS and Atom, cleaning, and hostile documents (SEC-05).</summary>
public sealed class PodcastFeedParserTests
{
    private const long MaxBytes = 1024 * 1024;

    /// <summary>Verifies that an RSS feed with iTunes tags is read: show, playable episodes only, no duplicates, text without markup.</summary>
    [Fact]
    public void Parse_RssWithItunesTags_ReadsShowAndEpisodes()
    {
        // Act
        var feed = PodcastFeedParser.Parse(FeedDocuments.Bytes(FeedDocuments.Rss), MaxBytes, 100);

        // Assert
        feed.IsSuccess.Should().BeTrue();
        var show = feed.Value;
        show.Title.Should().Be("Kava s Ivom");
        show.Author.Should().Be("Ivo Ivić");
        show.Description.Should().Be("Razgovori uz kavu & kroasan.");
        show.Language.Should().Be("hr");
        show.ImageUrl.Should().Be(new Uri("https://podcast.example.com/cover.jpg"));
        show.IsExplicit.Should().BeFalse();
        show.TimeToLive.Should().Be(TimeSpan.FromHours(2));
        show.Episodes.Select(episode => episode.FeedGuid).Should().Equal("kava-2", "kava-trailer");

        var first = show.Episodes[0];
        first.Title.Should().Be("Epizoda 2: Jutro");
        first.EnclosureUrl.Should().Be(new Uri("https://cdn.example.com/kava/2.mp3"));
        first.EnclosureLength.Should().Be(12_345_678);
        first.EnclosureType.Should().Be("audio/mpeg");
        first.PublishedAt.Should().Be(new DateTimeOffset(2026, 10, 13, 4, 30, 0, TimeSpan.Zero));
        first.DurationMs.Should().Be(3_723_000);
        first.SeasonNumber.Should().Be(1);
        first.EpisodeNumber.Should().Be(2);
        first.Description.Should().Be("alert(1) Drugi dio.");
        show.Episodes[1].EpisodeType.Should().Be(EpisodeType.Trailer);
        show.Episodes[1].DurationMs.Should().Be(95_000);
    }

    /// <summary>Verifies that an Atom feed is read.</summary>
    [Fact]
    public void Parse_Atom_ReadsShowAndEpisode()
    {
        // Act
        var feed = PodcastFeedParser.Parse(FeedDocuments.Bytes(FeedDocuments.Atom), MaxBytes, 100);

        // Assert
        feed.IsSuccess.Should().BeTrue();
        feed.Value.Title.Should().Be("Atomic Talk");
        feed.Value.Author.Should().Be("Ana Example");
        feed.Value.Language.Should().Be("en");
        var episode = feed.Value.Episodes.Should().ContainSingle().Subject;
        episode.FeedGuid.Should().Be("urn:uuid:7f0e8a10-0000-4000-8000-000000000001");
        episode.EnclosureUrl.Should().Be(new Uri("https://atom.example.com/1.m4a"));
        episode.PublishedAt.Should().Be(new DateTimeOffset(2026, 10, 1, 10, 0, 0, TimeSpan.Zero));
    }

    /// <summary>Verifies that hostile or broken documents are refused with an error, never an exception or a read file.</summary>
    /// <param name="scenario">What the document does.</param>
    /// <param name="code">The expected error code.</param>
    [Theory]
    [InlineData("externalEntity", "podcasts.feedInvalid")]
    [InlineData("entityExpansion", "podcasts.feedInvalid")]
    [InlineData("notXml", "podcasts.feedInvalid")]
    [InlineData("truncated", "podcasts.feedInvalid")]
    [InlineData("html", "podcasts.feedInvalid")]
    [InlineData("noTitle", "podcasts.feedUntitled")]
    [InlineData("empty", "podcasts.feedInvalid")]
    public void Parse_HostileOrBrokenDocument_ReturnsError(string scenario, string code)
    {
        // Arrange
        var document = scenario switch
        {
            "externalEntity" => FeedDocuments.ExternalEntity,
            "entityExpansion" => FeedDocuments.EntityExpansion,
            "notXml" => "{\"title\": \"json\"}",
            "truncated" => FeedDocuments.Rss[..(FeedDocuments.Rss.Length / 2)],
            "html" => "<html><body><h1>Not found</h1></body></html>",
            "noTitle" => "<rss version=\"2.0\"><channel><title>  </title></channel></rss>",
            _ => string.Empty,
        };

        // Act
        var feed = PodcastFeedParser.Parse(FeedDocuments.Bytes(document), MaxBytes, 100);

        // Assert
        feed.IsFailure.Should().BeTrue();
        feed.Error.Code.Should().Be(code);
    }

    /// <summary>Verifies that a document over the size limit is refused before it is read.</summary>
    [Fact]
    public void Parse_OverTheSizeLimit_ReturnsTooLarge()
    {
        // Act
        var feed = PodcastFeedParser.Parse(FeedDocuments.Bytes(FeedDocuments.Rss), maxBytes: 100, 100);

        // Assert
        feed.Error.Code.Should().Be("podcasts.feedTooLarge");
    }

    /// <summary>Verifies that only the first episodes up to the limit are kept, and addresses other than http(s) are dropped.</summary>
    [Fact]
    public void Parse_ManyEpisodesAndBadAddresses_KeepsTheLimitOfPlayableOnes()
    {
        // Arrange
        var items = new StringBuilder();
        for (var number = 1; number <= 10; number++)
        {
            items.Append(System.Globalization.CultureInfo.InvariantCulture, $"<item><title>E{number}</title><enclosure url=\"https://cdn.example.com/{number}.mp3\"/></item>");
        }

        items.Append("<item><title>File</title><enclosure url=\"file:///etc/passwd\"/></item>");
        items.Append("<item><title>Creds</title><enclosure url=\"https://user:pass@cdn.example.com/x.mp3\"/></item>");
        var document = $"<rss version=\"2.0\"><channel><title>Many</title>{items}</channel></rss>";

        // Act
        var all = PodcastFeedParser.Parse(FeedDocuments.Bytes(document), MaxBytes, 100);
        var limited = PodcastFeedParser.Parse(FeedDocuments.Bytes(document), MaxBytes, 3);

        // Assert
        all.Value.Episodes.Should().HaveCount(10);
        limited.Value.Episodes.Select(episode => episode.Title).Should().Equal("E1", "E2", "E3");
    }

    /// <summary>Verifies the duration formats feeds use, covering hh:mm:ss, mm:ss, seconds, and decimals.</summary>
    /// <param name="value">The <c>itunes:duration</c> value.</param>
    /// <param name="expected">The milliseconds, or <c>-1</c> for none.</param>
    [Theory]
    [InlineData("3600", 3_600_000)]
    [InlineData("45", 45_000)]
    [InlineData("1:30", 90_000)]
    [InlineData("45:15", 2_715_000)]
    [InlineData("0:45", 45_000)]
    [InlineData("01:02:03", 3_723_000)]
    [InlineData("02:30:15", 9_015_000)]
    [InlineData("0:05:00", 300_000)]
    [InlineData("62.5", 62_500)]
    [InlineData("120.75", 120_750)]
    [InlineData("abc", -1)]
    [InlineData("1:2:3:4", -1)]
    [InlineData("::", -1)]
    [InlineData("-5", -1)]
    [InlineData("0", -1)]
    [InlineData("1000000", -1)]
    [InlineData("", -1)]
    public void Duration_Formats_AreRead(string value, long expected)
    {
        // Act
        var duration = PodcastFeedParser.Duration(value);

        // Assert
        duration.Should().Be(expected < 0 ? null : expected);
    }

    /// <summary>Verifies that items without an enclosure are skipped while playable items are kept.</summary>
    [Fact]
    public void Parse_ItemWithoutEnclosure_IsSkipped()
    {
        // Arrange
        const string Xml = """
            <rss version="2.0">
              <channel>
                <title>Feed with Missing Enclosure</title>
                <item>
                  <title>Text Only Item</title>
                  <guid>item-1</guid>
                </item>
                <item>
                  <title>Audio Item</title>
                  <guid>item-2</guid>
                  <enclosure url="https://cdn.example.com/audio2.mp3" type="audio/mpeg"/>
                </item>
              </channel>
            </rss>
            """;

        // Act
        var feed = PodcastFeedParser.Parse(FeedDocuments.Bytes(Xml), MaxBytes, 10);

        // Assert
        feed.IsSuccess.Should().BeTrue();
        feed.Value.Episodes.Should().ContainSingle().Which.FeedGuid.Should().Be("item-2");
    }

    /// <summary>Verifies that items with duplicate GUIDs keep only the first occurrence.</summary>
    [Fact]
    public void Parse_DuplicateGuids_KeepsFirstOccurrence()
    {
        // Arrange
        const string Xml = """
            <rss version="2.0">
              <channel>
                <title>Feed with Duplicates</title>
                <item>
                  <title>First Version</title>
                  <guid>duplicate-guid</guid>
                  <enclosure url="https://cdn.example.com/first.mp3" type="audio/mpeg"/>
                </item>
                <item>
                  <title>Second Version</title>
                  <guid>duplicate-guid</guid>
                  <enclosure url="https://cdn.example.com/second.mp3" type="audio/mpeg"/>
                </item>
                <item>
                  <title>Unique Item</title>
                  <guid>unique-guid</guid>
                  <enclosure url="https://cdn.example.com/unique.mp3" type="audio/mpeg"/>
                </item>
              </channel>
            </rss>
            """;

        // Act
        var feed = PodcastFeedParser.Parse(FeedDocuments.Bytes(Xml), MaxBytes, 10);

        // Assert
        feed.IsSuccess.Should().BeTrue();
        feed.Value.Episodes.Select(e => e.FeedGuid).Should().Equal("duplicate-guid", "unique-guid");
        feed.Value.Episodes[0].Title.Should().Be("First Version");
    }

    /// <summary>Verifies that items with relative enclosure URLs are rejected as non-playable.</summary>
    [Fact]
    public void Parse_RelativeEnclosureUrls_AreSkipped()
    {
        // Arrange
        const string Xml = """
            <rss version="2.0">
              <channel>
                <title>Feed with Relative Enclosures</title>
                <item>
                  <title>Relative Root</title>
                  <guid>rel-1</guid>
                  <enclosure url="/media/ep1.mp3" type="audio/mpeg"/>
                </item>
                <item>
                  <title>Relative Path</title>
                  <guid>rel-2</guid>
                  <enclosure url="episodes/ep2.mp3" type="audio/mpeg"/>
                </item>
                <item>
                  <title>Absolute URL</title>
                  <guid>abs-1</guid>
                  <enclosure url="https://cdn.example.com/ep3.mp3" type="audio/mpeg"/>
                </item>
              </channel>
            </rss>
            """;

        // Act
        var feed = PodcastFeedParser.Parse(FeedDocuments.Bytes(Xml), MaxBytes, 10);

        // Assert
        feed.IsSuccess.Should().BeTrue();
        feed.Value.Episodes.Should().ContainSingle().Which.FeedGuid.Should().Be("abs-1");
    }

    /// <summary>Verifies that an unparseable or bad date leaves PublishedAt as null without failing the feed.</summary>
    [Theory]
    [InlineData("not a date")]
    [InlineData("99/99/9999 25:61:99")]
    [InlineData("Sun, 32 Oct 2026 25:99:99 GMT")]
    public void Parse_BadDate_ParsesEpisodeWithNullPublishedAt(string badDate)
    {
        // Arrange
        var xml = $"""
            <rss version="2.0">
              <channel>
                <title>Feed with Bad Date</title>
                <item>
                  <title>Episode</title>
                  <guid>ep-1</guid>
                  <pubDate>{badDate}</pubDate>
                  <enclosure url="https://cdn.example.com/ep.mp3" type="audio/mpeg"/>
                </item>
              </channel>
            </rss>
            """;

        // Act
        var feed = PodcastFeedParser.Parse(FeedDocuments.Bytes(xml), MaxBytes, 10);

        // Assert
        feed.IsSuccess.Should().BeTrue();
        var episode = feed.Value.Episodes.Should().ContainSingle().Subject;
        episode.PublishedAt.Should().BeNull();
    }

    /// <summary>Verifies the RSS date forms feeds use, all read as UTC.</summary>
    /// <param name="value">The <c>pubDate</c> value.</param>
    /// <param name="hourUtc">The expected hour in UTC, or <c>-1</c> for none.</param>
    [Theory]
    [InlineData("Tue, 13 Oct 2026 06:30:00 +0200", 4)]
    [InlineData("Tue, 13 Oct 2026 06:30:00 GMT", 6)]
    [InlineData("13 Oct 2026 06:30:00 EST", 11)]
    [InlineData("Tue, 13 Oct 2026 06:30:00 PDT", 13)]
    [InlineData("not a date", -1)]
    public void RssDate_Forms_AreReadAsUtc(string value, int hourUtc)
    {
        // Act
        var date = PodcastFeedParser.RssDate(value);

        // Assert
        if (hourUtc < 0)
        {
            date.Should().BeNull();
        }
        else
        {
            date.Should().NotBeNull();
            date.GetValueOrDefault().Offset.Should().Be(TimeSpan.Zero);
            date.GetValueOrDefault().Hour.Should().Be(hourUtc);
        }
    }
}
