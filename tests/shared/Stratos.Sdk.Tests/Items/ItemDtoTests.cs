// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Stratos.Sdk.Items;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Playback;
using Stratos.Sdk.Progress;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Tests.Items;

/// <summary>
/// Snapshot tests for the media item contracts.
/// </summary>
public sealed class ItemDtoTests
{
    private static readonly Guid _libraryId = Guid.Parse("0199c1a0-0000-7000-8000-000000000010");
    private static readonly Guid _seriesId = Guid.Parse("0199c1a0-0000-7000-8000-000000000020");
    private static readonly Guid _seasonId = Guid.Parse("0199c1a0-0000-7000-8000-000000000021");
    private static readonly Guid _episodeId = Guid.Parse("0199c1a0-0000-7000-8000-000000000022");
    private static readonly Guid _movieId = Guid.Parse("0199c1a0-0000-7000-8000-000000000023");
    private static readonly DateTimeOffset _now = new(2026, 10, 10, 8, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies the wire form of an episode in a list, with every optional member set.
    /// </summary>
    [Fact]
    public void Serialize_EpisodeSummary_MatchesSnapshot()
    {
        // Arrange
        var episode = new MediaItemSummaryDto
        {
            Id = _episodeId,
            LibraryId = _libraryId,
            MediaType = MediaType.Video,
            Kind = ItemKind.Episode,
            Title = "Pilot",
            DateAdded = _now,
            Images = [new ImageInfoDto(ImageType.Thumb, "/api/v1/items/0199c1a0-0000-7000-8000-000000000022/images/thumb?v=1", "LEHV6nWB2yk8pyo0adR*.7kCMdnj", 1920, 1080)],
            ExternalIds = new ExternalIdsDto(new Dictionary<string, string> { ["tvdb"] = "349232" }),
            ParentId = _seasonId,
            Year = 2008,
            DurationMs = 3_480_000,
            SeriesId = _seriesId,
            SeriesTitle = "Example Series",
            SeasonNumber = 1,
            EpisodeNumber = 1,
            UserData = new UserItemDataDto(1_200_000, false, _now.AddHours(-1)),
        };

        // Assert
        JsonSnapshot.ShouldMatch(episode, """
            {
              "id": "0199c1a0-0000-7000-8000-000000000022",
              "libraryId": "0199c1a0-0000-7000-8000-000000000010",
              "mediaType": "video",
              "kind": "episode",
              "title": "Pilot",
              "dateAdded": "2026-10-10T08:00:00Z",
              "images": [
                {
                  "type": "thumb",
                  "url": "/api/v1/items/0199c1a0-0000-7000-8000-000000000022/images/thumb?v=1",
                  "blurHash": "LEHV6nWB2yk8pyo0adR*.7kCMdnj",
                  "width": 1920,
                  "height": 1080
                }
              ],
              "externalIds": { "tvdb": "349232" },
              "parentId": "0199c1a0-0000-7000-8000-000000000021",
              "year": 2008,
              "durationMs": 3480000,
              "seriesId": "0199c1a0-0000-7000-8000-000000000020",
              "seriesTitle": "Example Series",
              "seasonNumber": 1,
              "episodeNumber": 1,
              "userData": { "positionMs": 1200000, "isPlayed": false, "lastPlayedAt": "2026-10-10T07:00:00Z" }
            }
            """);
    }

    /// <summary>
    /// Verifies that a summary with only the required members omits everything else except the two
    /// collections, which are always present.
    /// </summary>
    [Fact]
    public void Serialize_MinimalSummary_WritesRequiredMembersAndEmptyCollections()
    {
        // Arrange
        var series = new MediaItemSummaryDto
        {
            Id = _seriesId,
            LibraryId = _libraryId,
            MediaType = MediaType.Video,
            Kind = ItemKind.Series,
            Title = "Example Series",
            DateAdded = _now,
        };

        // Assert
        JsonSnapshot.ShouldMatch(series, """
            {
              "id": "0199c1a0-0000-7000-8000-000000000020",
              "libraryId": "0199c1a0-0000-7000-8000-000000000010",
              "mediaType": "video",
              "kind": "series",
              "title": "Example Series",
              "dateAdded": "2026-10-10T08:00:00Z",
              "images": [],
              "externalIds": {}
            }
            """);
    }

    /// <summary>
    /// Verifies that the list facets of CAPI-16 (genres, studio, official rating) are written when set and omitted when not.
    /// </summary>
    [Fact]
    public void Serialize_SummaryWithFacets_WritesGenresStudioAndOfficialRating()
    {
        // Arrange
        var movie = new MediaItemSummaryDto
        {
            Id = _seriesId,
            LibraryId = _libraryId,
            MediaType = MediaType.Video,
            Kind = ItemKind.Movie,
            Title = "Example",
            DateAdded = _now,
            Genres = ["Drama", "Action"],
            Studio = "Example Studio",
            OfficialRating = "PG-13",
        };

        // Assert
        JsonSnapshot.ShouldMatch(movie, """
            {
              "id": "0199c1a0-0000-7000-8000-000000000020",
              "libraryId": "0199c1a0-0000-7000-8000-000000000010",
              "mediaType": "video",
              "kind": "movie",
              "title": "Example",
              "dateAdded": "2026-10-10T08:00:00Z",
              "images": [],
              "externalIds": {},
              "genres": [
                "Drama",
                "Action"
              ],
              "studio": "Example Studio",
              "officialRating": "PG-13"
            }
            """);
    }

    /// <summary>
    /// Verifies the wire form of a movie's detail, including its streams.
    /// </summary>
    [Fact]
    public void Serialize_MovieDetail_MatchesSnapshot()
    {
        // Arrange
        var movie = new MediaItemDetailDto
        {
            Id = _movieId,
            LibraryId = _libraryId,
            MediaType = MediaType.Video,
            Kind = ItemKind.Movie,
            Title = "Example Movie",
            DateAdded = _now,
            Images = [new ImageInfoDto(ImageType.Primary, "/api/v1/items/0199c1a0-0000-7000-8000-000000000023/images/primary?v=3", "LEHV6nWB2yk8pyo0adR*.7kCMdnj", 2000, 3000)],
            ExternalIds = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "603", ["imdb"] = "tt0133093" }),
            Year = 1999,
            DurationMs = 8_160_000,
            OriginalTitle = "Beispielfilm",
            Overview = "A test fixture.",
            Tagline = "Fixtures all the way down.",
            Genres = ["Action", "Science Fiction"],
            ReleaseDate = new DateOnly(1999, 3, 31),
            Certification = "FSK 16",
            MinimumAge = 16,
            CommunityRating = 8.2,
            Container = "mkv",
            SizeBytes = 42_949_672_960,
            Bitrate = 42_000_000,
            People =
            [
                new PersonDto("Keanu Reeves", PersonKind.Actor, 0, "Neo", "/api/v1/items/0199c1a0-0000-7000-8000-000000000023/people/0/image"),
                new PersonDto("Lana Wachowski", PersonKind.Director, 1)
                {
                    Id = Guid.Parse("0199c1a0-0000-7000-8000-000000000042"),
                },
            ],
            Streams =
            [
                new MediaStreamDto
                {
                    Index = 0, Kind = MediaStreamKind.Video, Codec = "hevc", Profile = "Main 10", Level = 153, Bitrate = 38_000_000,
                    IsDefault = true, Width = 3840, Height = 2160, FrameRate = 23.976, BitDepth = 10, Hdr = HdrFormat.DolbyVision,
                },
                new MediaStreamDto
                {
                    Index = 1, Kind = MediaStreamKind.Audio, Codec = "eac3", Bitrate = 768_000, Language = "eng", LanguageTag = "en", Title = "Surround 5.1",
                    IsDefault = true, Channels = 6, SampleRate = 48_000,
                },
                new MediaStreamDto { Index = 2, Kind = MediaStreamKind.Subtitle, Codec = "subrip", Language = "hr", IsForced = true, IsExternal = true },
            ],
            ExternalRatings = [new ExternalRatingDto("tmdb", 8.4, 10, 2100), new ExternalRatingDto("rotten_tomatoes_critics", 88, 100)],
        };

        // Assert
        JsonSnapshot.ShouldMatch(movie, """
            {
              "originalTitle": "Beispielfilm",
              "tagline": "Fixtures all the way down.",
              "releaseDate": "1999-03-31",
              "certification": "FSK 16",
              "minimumAge": 16,
              "communityRating": 8.2,
              "container": "mkv",
              "sizeBytes": 42949672960,
              "bitrate": 42000000,
              "people": [
                { "name": "Keanu Reeves", "kind": "actor", "order": 0, "role": "Neo", "imageUrl": "/api/v1/items/0199c1a0-0000-7000-8000-000000000023/people/0/image" },
                { "name": "Lana Wachowski", "kind": "director", "order": 1, "id": "0199c1a0-0000-7000-8000-000000000042" }
              ],
              "parts": [],
              "streams": [
                {
                  "index": 0, "kind": "video", "codec": "hevc", "profile": "Main 10", "level": 153, "bitrate": 38000000,
                  "isDefault": true, "isForced": false, "isHearingImpaired": false, "needsBurnIn": false, "isExternal": false,
                  "width": 3840, "height": 2160, "frameRate": 23.976, "bitDepth": 10, "hdr": "dolbyVision"
                },
                {
                  "index": 1, "kind": "audio", "codec": "eac3", "bitrate": 768000, "language": "eng", "languageTag": "en", "title": "Surround 5.1",
                  "isDefault": true, "isForced": false, "isHearingImpaired": false, "needsBurnIn": false, "isExternal": false, "channels": 6, "sampleRate": 48000
                },
                {
                  "index": 2, "kind": "subtitle", "codec": "subrip", "language": "hr",
                  "isDefault": false, "isForced": true, "isHearingImpaired": false, "needsBurnIn": false, "isExternal": true
                }
              ],
              "externalRatings": [
                { "source": "tmdb", "value": 8.4, "scale": 10, "voteCount": 2100 },
                { "source": "rotten_tomatoes_critics", "value": 88, "scale": 100 }
              ],
              "id": "0199c1a0-0000-7000-8000-000000000023",
              "libraryId": "0199c1a0-0000-7000-8000-000000000010",
              "mediaType": "video",
              "kind": "movie",
              "title": "Example Movie",
              "dateAdded": "2026-10-10T08:00:00Z",
              "images": [
                {
                  "type": "primary",
                  "url": "/api/v1/items/0199c1a0-0000-7000-8000-000000000023/images/primary?v=3",
                  "blurHash": "LEHV6nWB2yk8pyo0adR*.7kCMdnj",
                  "width": 2000,
                  "height": 3000
                }
              ],
              "externalIds": { "imdb": "tt0133093", "tmdb": "603" },
              "overview": "A test fixture.",
              "genres": [ "Action", "Science Fiction" ],
              "year": 1999,
              "durationMs": 8160000
            }
            """);
    }

    /// <summary>
    /// Verifies that an item whose kind this SDK version does not know is still read, with the kind kept.
    /// </summary>
    [Fact]
    public void Deserialize_ItemWithKindFromANewerServer_KeepsTheKind()
    {
        // Arrange
        const string Json = """
            {
              "id": "0199c1a0-0000-7000-8000-000000000023",
              "libraryId": "0199c1a0-0000-7000-8000-000000000010",
              "mediaType": "video",
              "kind": "myPlugin.lecture",
              "title": "Lecture 1",
              "dateAdded": "2026-10-10T08:00:00Z",
              "addedInALaterVersion": { "anything": 1 }
            }
            """;

        // Act
        var item = JsonSerializer.Deserialize<MediaItemSummaryDto>(Json, StratosJson.Options);

        // Assert
        item.Should().NotBeNull();
        item.Kind.Value.Should().Be("myPlugin.lecture");
        item.Images.Should().BeEmpty();
        item.ExternalIds.Should().Be(ExternalIdsDto.Empty);
    }

    /// <summary>
    /// Verifies that collections missing from the JSON are read as empty, never as <c>null</c>,
    /// through both the shared options and the source-generated context.
    /// </summary>
    [Fact]
    public void Deserialize_DetailWithoutCollections_ReadsThemAsEmpty()
    {
        // Arrange
        const string Json = """
            { "id": "0199c1a0-0000-7000-8000-000000000023", "libraryId": "0199c1a0-0000-7000-8000-000000000010", "mediaType": "video", "kind": "movie", "title": "Example Movie", "dateAdded": "2026-10-10T08:00:00Z" }
            """;

        // Act
        var fromOptions = JsonSerializer.Deserialize<MediaItemDetailDto>(Json, StratosJson.Options);
        var fromContext = JsonSerializer.Deserialize(Json, StratosJsonContext.Default.MediaItemDetailDto);

        // Assert
        foreach (var item in new[] { fromOptions, fromContext })
        {
            item.Should().NotBeNull();
            item.Images.Should().BeEmpty();
            item.ExternalIds.Should().Be(ExternalIdsDto.Empty);
            item.Genres.Should().BeNull("the member lives on the summary and is omitted when absent");
            item.Streams.Should().BeEmpty();
        }
    }

    /// <summary>
    /// Verifies that an explicit <c>null</c> for a collection is rejected.
    /// </summary>
    [Fact]
    public void Deserialize_NullCollection_ThrowsJsonException()
    {
        // Arrange
        const string Json = """
            { "id": "0199c1a0-0000-7000-8000-000000000023", "libraryId": "0199c1a0-0000-7000-8000-000000000010", "mediaType": "video", "kind": "movie", "title": "Example Movie", "dateAdded": "2026-10-10T08:00:00Z", "images": null }
            """;

        // Act
        var act = () => JsonSerializer.Deserialize<MediaItemSummaryDto>(Json, StratosJson.Options);

        // Assert
        act.Should().Throw<JsonException>();
    }

    /// <summary>
    /// Verifies that an item without one of its required members is rejected.
    /// </summary>
    [Fact]
    public void Deserialize_ItemWithoutTitle_ThrowsJsonException()
    {
        // Arrange
        const string Json = """
            { "id": "0199c1a0-0000-7000-8000-000000000023", "libraryId": "0199c1a0-0000-7000-8000-000000000010", "mediaType": "video", "kind": "movie", "dateAdded": "2026-10-10T08:00:00Z" }
            """;

        // Act
        var act = () => JsonSerializer.Deserialize<MediaItemSummaryDto>(Json, StratosJson.Options);

        // Assert
        act.Should().Throw<JsonException>();
    }

    /// <summary>Verifies that a playable part can round-trip before its duration is known.</summary>
    [Fact]
    public void Serialize_OmitUnprobedPartDuration_RoundTrips()
    {
        var part = new MediaPartDto(_movieId);
        var json = JsonSerializer.Serialize(part, StratosJson.Options);

        json.Should().Be("""{"id":"0199c1a0-0000-7000-8000-000000000023"}""");
        JsonSerializer.Deserialize<MediaPartDto>(json, StratosJson.Options).Should().Be(part);
    }

    /// <summary>
    /// Verifies the wire form of a page of items, the shape every list endpoint returns.
    /// </summary>
    [Fact]
    public void Serialize_PageOfSummaries_MatchesSnapshot()
    {
        // Arrange
        MediaItemSummaryDto[] items =
        [
            new() { Id = _movieId, LibraryId = _libraryId, MediaType = MediaType.Video, Kind = ItemKind.Movie, Title = "Example Movie", DateAdded = _now },
        ];
        var page = PagedResult.Create(items, new PageRequest(2, 1), 5);

        // Assert
        JsonSnapshot.ShouldMatch(page, """
            {
              "items": [
                {
                  "id": "0199c1a0-0000-7000-8000-000000000023",
                  "libraryId": "0199c1a0-0000-7000-8000-000000000010",
                  "mediaType": "video",
                  "kind": "movie",
                  "title": "Example Movie",
                  "dateAdded": "2026-10-10T08:00:00Z",
                  "images": [],
                  "externalIds": {}
                }
              ],
              "page": 2,
              "pageSize": 1,
              "totalItems": 5,
              "totalPages": 5
            }
            """);
    }
}
