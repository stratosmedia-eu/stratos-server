// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Migration.Plex;

namespace Stratos.Core.Tests.Migration.Plex;

/// <summary>Tests the matching rules of the Plex import (MIG-01.2).</summary>
public sealed class PlexMatcherTests
{
    private static readonly PlexImportMapping _mapping = new([new PlexRootMapping("/plex/films", "/media/films"), new PlexRootMapping("/plex/tv", "smb://nas/tv")], new Dictionary<long, Guid>());

    private static readonly IReadOnlyDictionary<string, string> _none = new Dictionary<string, string>();

    private static Dictionary<string, string> Ids(string provider, string id) => new Dictionary<string, string> { [provider] = id };

    private static ImportTargetItem Target(string kind, Guid? parent = null, int? index = null, int? indexEnd = null, IReadOnlyDictionary<string, string>? ids = null, params ImportTargetFile[] files) =>
        new(Guid.CreateVersion7(), kind, parent, index, indexEnd, ids ?? _none, files);

    private static PlexItem Plex(long id, PlexItemKind kind, long? parent = null, int? index = null, IReadOnlyDictionary<string, string>? ids = null, params PlexFile[] files) =>
        new(id, kind, parent, "plex://x/" + id, index, ids ?? _none, files, null);

    /// <summary>Verifies that a film with the same external ID matches by it, whatever its file is called.</summary>
    [Fact]
    public void Match_FilmWithSameExternalId_MatchesByExternalId()
    {
        // Arrange
        var film = Target("movie", ids: Ids("tmdb", "603"));
        var other = Target("movie", ids: Ids("tmdb", "604"));

        // Act
        var result = PlexMatcher.Match([Plex(1, PlexItemKind.Movie, ids: Ids("tmdb", "603"))], [film, other], PlexImportMapping.None);

        // Assert
        result[1].Should().Be(new PlexMatch(PlexMatchRule.ExternalId, film.Id));
    }

    /// <summary>Verifies that two Stratos films with one ID are told apart by the file under the mapped root, and that a different size is reported as a path-only match.</summary>
    [Fact]
    public void Match_SharedExternalId_FileDecides()
    {
        // Arrange
        var cut = Target("movie", ids: Ids("tmdb", "7"), files: new ImportTargetFile("/media/films", "A/a.mkv", 100));
        var theatrical = Target("movie", ids: Ids("tmdb", "7"), files: new ImportTargetFile("/media/films", "B/b.mkv", 200));
        var item = Plex(1, PlexItemKind.Movie, ids: Ids("tmdb", "7"), files: new PlexFile("/plex/films/B/b.mkv", 999));

        // Act
        var result = PlexMatcher.Match([item], [cut, theatrical], _mapping);

        // Assert
        result[1].Should().Be(new PlexMatch(PlexMatchRule.Path, theatrical.Id));
    }

    /// <summary>Verifies that a film with no ID matches by path and size, and by file name and size when no folder is mapped.</summary>
    [Fact]
    public void Match_NoIds_PathThenFileName()
    {
        // Arrange
        var film = Target("movie", files: new ImportTargetFile("/media/films", "Dir/film.mkv", 500));
        var moved = Target("movie", files: new ImportTargetFile("/elsewhere", "Moved.MKV", 700));
        var items = new[]
        {
            Plex(1, PlexItemKind.Movie, files: new PlexFile("/plex/films/Dir/film.mkv", 500)),
            Plex(2, PlexItemKind.Movie, files: new PlexFile("/unmapped/moved.mkv", 700)),
            Plex(3, PlexItemKind.Movie, files: new PlexFile("/unmapped/none.mkv", 1)),
        };

        // Act
        var result = PlexMatcher.Match(items, [film, moved], _mapping);

        // Assert
        result[1].Should().Be(new PlexMatch(PlexMatchRule.PathAndSize, film.Id));
        result[2].Should().Be(new PlexMatch(PlexMatchRule.FileNameAndSize, moved.Id));
        result[3].Should().Be(PlexMatch.Unmatched);
    }

    /// <summary>Verifies that seasons and episodes follow their show by number, including an episode inside a multi-episode file.</summary>
    [Fact]
    public void Match_ShowSeasonEpisode_MatchesByNumbers()
    {
        // Arrange
        var series = Target("series", ids: Ids("tvdb", "81189"));
        var season = Target("season", series.Id, index: 2);
        var one = Target("episode", season.Id, index: 1);
        var two = Target("episode", season.Id, index: 2, indexEnd: 3);
        var items = new[]
        {
            Plex(1, PlexItemKind.Show, ids: Ids("tvdb", "81189")),
            Plex(2, PlexItemKind.Season, parent: 1, index: 2),
            Plex(3, PlexItemKind.Episode, parent: 2, index: 1),
            Plex(4, PlexItemKind.Episode, parent: 2, index: 3),
            Plex(5, PlexItemKind.Episode, parent: 2, index: 9),
        };

        // Act
        var result = PlexMatcher.Match(items, [series, season, one, two], _mapping);

        // Assert
        result[1].Rule.Should().Be(PlexMatchRule.ExternalId);
        result[2].Should().Be(new PlexMatch(PlexMatchRule.Numbers, season.Id));
        result[3].Should().Be(new PlexMatch(PlexMatchRule.Numbers, one.Id));
        result[4].Should().Be(new PlexMatch(PlexMatchRule.Numbers, two.Id));
        result[5].Should().Be(PlexMatch.Unmatched);
    }

    /// <summary>Verifies that a show without an ID is known through an episode that matched by file.</summary>
    [Fact]
    public void Match_ShowWithoutId_FollowsEpisodeByFile()
    {
        // Arrange
        var series = Target("series");
        var season = Target("season", series.Id, index: 1);
        var episode = Target("episode", season.Id, index: 1, files: new ImportTargetFile("smb://nas/tv", "Show/S01E01.mkv", 42));
        var items = new[]
        {
            Plex(1, PlexItemKind.Show),
            Plex(2, PlexItemKind.Season, parent: 1, index: 7),
            Plex(3, PlexItemKind.Episode, parent: 2, index: 5, files: new PlexFile("/plex/tv/Show/S01E01.mkv", 42)),
        };

        // Act
        var result = PlexMatcher.Match(items, [series, season, episode], _mapping);

        // Assert
        result[3].Should().Be(new PlexMatch(PlexMatchRule.PathAndSize, episode.Id));
        result[2].Should().Be(new PlexMatch(PlexMatchRule.ViaEpisode, season.Id));
        result[1].Should().Be(new PlexMatch(PlexMatchRule.ViaEpisode, series.Id));
    }

    /// <summary>Verifies that two equally good candidates are reported as ambiguous and not guessed.</summary>
    [Fact]
    public void Match_TwoEqualCandidates_IsAmbiguous()
    {
        // Arrange
        var first = Target("movie", files: new ImportTargetFile("/a", "same.mkv", 5));
        var second = Target("movie", files: new ImportTargetFile("/b", "same.mkv", 5));

        // Act
        var result = PlexMatcher.Match([Plex(1, PlexItemKind.Movie, files: new PlexFile("/x/same.mkv", 5))], [first, second], PlexImportMapping.None);

        // Assert
        result[1].Rule.Should().Be(PlexMatchRule.Ambiguous);
        result[1].Id.Should().BeNull();
    }
}
