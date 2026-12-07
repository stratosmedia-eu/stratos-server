// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Comics;
using Stratos.Sdk.Ebooks;
using Stratos.Sdk.Invites;
using Stratos.Sdk.Music;
using Stratos.Sdk.Podcasts;
using Stratos.Sdk.Server;

namespace Stratos.Sdk.Tests.Serialization;

/// <summary>
/// Verifies JSON round-trip serialization for SDK contracts: camelCase naming, omitted nulls,
/// durations as ms long, and UTC ISO 8601 timestamps.
/// </summary>
public sealed class SdkJsonRoundTripTests
{
    private static readonly DateTimeOffset _utcTime1 = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _utcTime2 = new(2026, 10, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid _guid1 = Guid.Parse("0199c1a0-0000-7000-8000-000000000010");
    private static readonly Guid _guid2 = Guid.Parse("0199c1a0-0000-7000-8000-000000000020");

    /// <summary>
    /// Verifies round-trip serialization of <see cref="AdminPathDto"/> with and without a custom path.
    /// </summary>
    [Fact]
    public void RoundTrip_AdminPathDto()
    {
        JsonSnapshot.ShouldMatch(new AdminPathDto(null), "{}");
        JsonSnapshot.ShouldMatch(new AdminPathDto("secret-path"), """{"path":"secret-path"}""");
    }

    /// <summary>
    /// Verifies round-trip serialization of <see cref="SetAdminPathRequest"/>.
    /// </summary>
    [Fact]
    public void RoundTrip_SetAdminPathRequest()
    {
        JsonSnapshot.ShouldMatch(new SetAdminPathRequest("custom-admin"), """{"path":"custom-admin"}""");
    }

    /// <summary>
    /// Verifies round-trip serialization of <see cref="ScannerSettingsDto"/>.
    /// </summary>
    [Fact]
    public void RoundTrip_ScannerSettingsDto()
    {
        JsonSnapshot.ShouldMatch(new ScannerSettingsDto(true, 7), """{"enabled":true,"blockDays":7}""");
    }

    /// <summary>
    /// Verifies round-trip serialization of <see cref="SetScannerSettingsRequest"/> with and without values.
    /// </summary>
    [Fact]
    public void RoundTrip_SetScannerSettingsRequest()
    {
        JsonSnapshot.ShouldMatch(new SetScannerSettingsRequest(), "{}");
        JsonSnapshot.ShouldMatch(new SetScannerSettingsRequest(true, 14), """{"enabled":true,"blockDays":14}""");
    }

    /// <summary>
    /// Verifies round-trip serialization of <see cref="ScannerBlockDto"/> with UTC timestamps.
    /// </summary>
    [Fact]
    public void RoundTrip_ScannerBlockDto()
    {
        var block = new ScannerBlockDto("trap:caller-token", "trap", _utcTime1, _utcTime2);
        JsonSnapshot.ShouldMatch(block, """
            {
              "key": "trap:caller-token",
              "reason": "trap",
              "blockedAt": "2026-10-26T12:00:00Z",
              "expiresAt": "2026-10-27T12:00:00Z"
            }
            """);
    }

    /// <summary>
    /// Verifies round-trip serialization of <see cref="StatusSettingsDto"/>.
    /// </summary>
    [Fact]
    public void RoundTrip_StatusSettingsDto()
    {
        JsonSnapshot.ShouldMatch(new StatusSettingsDto(true, false), """
            {"homeNetworkCountsEnabled":true,"remoteAccessEnabled":false}
            """);
    }

    /// <summary>
    /// Verifies round-trip serialization of <see cref="ComicPageDto"/> with and without dimensions.
    /// </summary>
    [Fact]
    public void RoundTrip_ComicPageDto()
    {
        var withoutDimensions = new ComicPageDto(1, 1048576, false, "FrontCover");
        JsonSnapshot.ShouldMatch(withoutDimensions, """
            {"page":1,"sizeBytes":1048576,"isDoublePage":false,"type":"FrontCover"}
            """);

        var withDimensions = new ComicPageDto(2, 2097152, true, "Story", 1920, 1080);
        JsonSnapshot.ShouldMatch(withDimensions, """
            {"page":2,"sizeBytes":2097152,"isDoublePage":true,"type":"Story","width":1920,"height":1080}
            """);
    }

    /// <summary>
    /// Verifies round-trip serialization of <see cref="ComicReadingProgressDto"/> with page count and timestamp.
    /// </summary>
    [Fact]
    public void RoundTrip_ComicReadingProgressDto()
    {
        var progress = new ComicReadingProgressDto(12, 36, _utcTime1);
        JsonSnapshot.ShouldMatch(progress, """
            {"page":12,"pageCount":36,"updatedAt":"2026-10-26T12:00:00Z"}
            """);
    }

    /// <summary>
    /// Verifies round-trip serialization of <see cref="SaveComicProgressRequest"/>.
    /// </summary>
    [Fact]
    public void RoundTrip_SaveComicProgressRequest()
    {
        JsonSnapshot.ShouldMatch(new SaveComicProgressRequest(15, 36), """{"page":15,"pageCount":36}""");
    }

    /// <summary>
    /// Verifies round-trip serialization of <see cref="EbookReadingProgressDto"/> with and without CFI/percentage.
    /// </summary>
    [Fact]
    public void RoundTrip_EbookReadingProgressDto()
    {
        var minimal = new EbookReadingProgressDto(_utcTime1);
        JsonSnapshot.ShouldMatch(minimal, """{"updatedAt":"2026-10-26T12:00:00Z"}""");

        var full = new EbookReadingProgressDto(_utcTime1, 42.50m, "epubcfi(/6/4[chap01]!/4/2/10)");
        JsonSnapshot.ShouldMatch(full, """
            {
              "updatedAt": "2026-10-26T12:00:00Z",
              "percentage": 42.50,
              "cfi": "epubcfi(/6/4[chap01]!/4/2/10)"
            }
            """);
    }

    /// <summary>
    /// Verifies round-trip serialization of <see cref="SaveEbookProgressRequest"/> with and without optional fields.
    /// </summary>
    [Fact]
    public void RoundTrip_SaveEbookProgressRequest()
    {
        JsonSnapshot.ShouldMatch(new SaveEbookProgressRequest(), "{}");
        JsonSnapshot.ShouldMatch(new SaveEbookProgressRequest("epubcfi(/6/4!/4)", 35.75m), """
            {"cfi":"epubcfi(/6/4!/4)","percentage":35.75}
            """);
    }

    /// <summary>
    /// Verifies round-trip serialization of <see cref="PodcastDiscoveryRequest"/>.
    /// </summary>
    [Fact]
    public void RoundTrip_PodcastDiscoveryRequest()
    {
        JsonSnapshot.ShouldMatch(new PodcastDiscoveryRequest("science history", 25), """
            {"query":"science history","limit":25}
            """);
    }

    /// <summary>
    /// Verifies round-trip serialization of <see cref="PodcastDiscoveryEntry"/> with and without optional author/directory.
    /// </summary>
    [Fact]
    public void RoundTrip_PodcastDiscoveryEntry()
    {
        var entry = new PodcastDiscoveryEntry("Tech Daily", "https://example.com/feed.xml", "Author Name", "https://example.com/show/1");
        JsonSnapshot.ShouldMatch(entry, """
            {
              "title": "Tech Daily",
              "feedUrl": "https://example.com/feed.xml",
              "author": "Author Name",
              "directoryUrl": "https://example.com/show/1"
            }
            """);

        var minimal = new PodcastDiscoveryEntry("Tech Daily", "https://example.com/feed.xml");
        JsonSnapshot.ShouldMatch(minimal, """
            {"title":"Tech Daily","feedUrl":"https://example.com/feed.xml"}
            """);
    }

    /// <summary>
    /// Verifies round-trip serialization of <see cref="InviteRedeemedDto"/>.
    /// </summary>
    [Fact]
    public void RoundTrip_InviteRedeemedDto()
    {
        var redeemed = new InviteRedeemedDto(_guid1, _guid2);
        JsonSnapshot.ShouldMatch(redeemed, """
            {
              "accountId": "0199c1a0-0000-7000-8000-000000000010",
              "profileId": "0199c1a0-0000-7000-8000-000000000020"
            }
            """);
    }

    /// <summary>
    /// Verifies round-trip serialization of <see cref="PlaylistDto"/> with milliseconds duration and timestamps.
    /// </summary>
    [Fact]
    public void RoundTrip_PlaylistDto()
    {
        var playlist = new PlaylistDto(_guid1, "Favorites", 12, 2_450_000L, _utcTime1, _utcTime2);
        JsonSnapshot.ShouldMatch(playlist, """
            {
              "id": "0199c1a0-0000-7000-8000-000000000010",
              "name": "Favorites",
              "trackCount": 12,
              "durationMs": 2450000,
              "dateCreated": "2026-10-26T12:00:00Z",
              "dateModified": "2026-10-27T12:00:00Z"
            }
            """);
    }
}
