// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;

namespace Stratos.Plugin.Podcasts.Tests.Feeds;

/// <summary>Hand-written feeds for the tests: invented shows on example.com, in the shapes real feeds have.</summary>
internal static class FeedDocuments
{
    /// <summary>An RSS 2.0 feed with iTunes tags: two playable episodes, one without an enclosure, one duplicate.</summary>
    public const string Rss = """
        <?xml version="1.0" encoding="UTF-8"?>
        <rss version="2.0" xmlns:itunes="http://www.itunes.com/dtds/podcast-1.0.dtd" xmlns:content="http://purl.org/rss/1.0/modules/content/">
          <channel>
            <title>Kava s <b>Ivom</b></title>
            <link>https://podcast.example.com/kava</link>
            <language>hr</language>
            <ttl>120</ttl>
            <itunes:author>Ivo Ivić</itunes:author>
            <itunes:image href="https://podcast.example.com/cover.jpg"/>
            <itunes:explicit>false</itunes:explicit>
            <description><![CDATA[<p>Razgovori uz <i>kavu</i> &amp; kroasan.</p>]]></description>
            <item>
              <title>Epizoda 2: Jutro</title>
              <guid isPermaLink="false">kava-2</guid>
              <pubDate>Tue, 13 Oct 2026 06:30:00 +0200</pubDate>
              <enclosure url="https://cdn.example.com/kava/2.mp3" length="12345678" type="audio/mpeg"/>
              <itunes:duration>01:02:03</itunes:duration>
              <itunes:season>1</itunes:season>
              <itunes:episode>2</itunes:episode>
              <itunes:episodeType>full</itunes:episodeType>
              <content:encoded><![CDATA[<script>alert(1)</script><p>Drugi dio.</p>]]></content:encoded>
            </item>
            <item>
              <title>Najava</title>
              <guid>kava-trailer</guid>
              <pubDate>Mon, 05 Oct 2026 08:00:00 GMT</pubDate>
              <enclosure url="https://cdn.example.com/kava/trailer.mp3" type="audio/mpeg"/>
              <itunes:duration>95</itunes:duration>
              <itunes:episodeType>trailer</itunes:episodeType>
            </item>
            <item>
              <title>Bez datoteke</title>
              <guid>kava-text</guid>
            </item>
            <item>
              <title>Epizoda 2 opet</title>
              <guid>kava-2</guid>
              <enclosure url="https://cdn.example.com/kava/2-copy.mp3" type="audio/mpeg"/>
            </item>
          </channel>
        </rss>
        """;

    /// <summary>An Atom feed with one episode.</summary>
    public const string Atom = """
        <?xml version="1.0" encoding="utf-8"?>
        <feed xmlns="http://www.w3.org/2005/Atom" xml:lang="en">
          <title>Atomic Talk</title>
          <author><name>Ana Example</name></author>
          <link rel="alternate" href="https://atom.example.com/"/>
          <entry>
            <id>urn:uuid:7f0e8a10-0000-4000-8000-000000000001</id>
            <title>First</title>
            <published>2026-10-01T10:00:00Z</published>
            <link rel="enclosure" href="https://atom.example.com/1.m4a" type="audio/mp4" length="999"/>
            <summary>Hello.</summary>
          </entry>
        </feed>
        """;

    /// <summary>A feed that declares an external entity reading a local file (XXE).</summary>
    public const string ExternalEntity = """
        <?xml version="1.0"?>
        <!DOCTYPE rss [ <!ENTITY secret SYSTEM "file:///etc/passwd"> ]>
        <rss version="2.0"><channel><title>&secret;</title></channel></rss>
        """;

    /// <summary>A feed that expands nested entities ("billion laughs").</summary>
    public const string EntityExpansion = """
        <?xml version="1.0"?>
        <!DOCTYPE lolz [
          <!ENTITY lol "lol">
          <!ENTITY lol2 "&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;">
          <!ENTITY lol3 "&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;&lol2;">
          <!ENTITY lol4 "&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;&lol3;">
        ]>
        <rss version="2.0"><channel><title>&lol4;</title></channel></rss>
        """;

    /// <summary>Gets the bytes of a document, as a server would send them.</summary>
    /// <param name="document">The document.</param>
    /// <returns>Its UTF-8 bytes.</returns>
    public static byte[] Bytes(string document) => Encoding.UTF8.GetBytes(document);
}
