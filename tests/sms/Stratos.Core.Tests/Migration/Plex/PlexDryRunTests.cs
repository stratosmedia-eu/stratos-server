// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Migration.Plex;

namespace Stratos.Core.Tests.Migration.Plex;

/// <summary>Tests the counts of the Plex dry run (MIG-01.2).</summary>
public sealed class PlexDryRunTests
{
    /// <summary>Verifies the watch-state, marker, collection and poster counts for a small library with one mapped and one unmapped account.</summary>
    [Fact]
    public void Count_SmallLibrary_CountsEverything()
    {
        // Arrange
        var film = new ImportTargetItem(Guid.CreateVersion7(), "movie", null, null, null, new Dictionary<string, string> { ["tmdb"] = "1" }, []);
        var none = new Dictionary<string, string>();
        var snapshot = new PlexSnapshot(
            [
                new PlexItem(1, PlexItemKind.Movie, null, "g1", null, new Dictionary<string, string> { ["tmdb"] = "1" }, [], "metadata://posters/x"),
                new PlexItem(2, PlexItemKind.Movie, null, "g2", null, none, [], "upload://posters/y"),
            ],
            [
                new PlexWatchState(10, "g1", 0, 2, 8.0, null),
                new PlexWatchState(10, "g2", 5000, 0, null, null),
                new PlexWatchState(11, "g1", 4000, 0, null, null),
                new PlexWatchState(10, "gone", 0, 1, null, null),
                new PlexWatchState(10, "g1", 0, 0, null, null),
            ],
            [new PlexMarker(1, "intro", 0, 1000), new PlexMarker(2, "credits", 5, 6)],
            [new PlexCollectionGroup("c", [1, 2], null), new PlexCollectionGroup("d", [1], "https://x")],
            [new PlexPlaylist([1], false), new PlexPlaylist([], true)],
            [10, 11]);
        var profile = Guid.CreateVersion7();

        // Act
        var report = PlexDryRun.Count(snapshot, [film], new PlexImportMapping([], new Dictionary<long, Guid> { [10] = profile }));

        // Assert
        report.Items[PlexItemKind.Movie].Total.Should().Be(2);
        report.Items[PlexItemKind.Movie].Matched.Should().Be(1);
        report.Items[PlexItemKind.Movie].Unmatched.Should().Be(1);
        report.WatchStates.Should().Be(new PlexWatchCounts(Rows: 5, WithData: 4, ForMatched: 2, WouldApply: 1, ItemUnknown: 1, ItemUnmatched: 1, AccountUnmapped: 1, Watched: 1, Positions: 0, InProgress: 0, Ratings: 1));
        report.Markers.Should().Be(new PlexMarkerCounts(2, 1, 1, 1));
        report.Collections.Should().Be(new PlexGroupCounts(2, 3, 2, 1));
        report.Playlists.Should().Be(new PlexGroupCounts(1, 1, 1, 1));
        report.SmartPlaylists.Should().Be(1);
        report.Posters.Should().BeEquivalentTo(new Dictionary<string, int> { ["metadata"] = 1, ["upload"] = 1, ["https"] = 1 });
        report.ToText().Should().Contain("Nothing was changed");
    }

    /// <summary>Verifies that a mapping file is read, and that bad ones are refused with a message and not an exception.</summary>
    [Fact]
    public void Parse_MappingFile_ReadsRootsAndAccounts()
    {
        // Arrange
        var profile = Guid.CreateVersion7();
        var good = $$"""{"roots":[{"plex":"/p","stratos":"/s"}],"accounts":[{"plex":4,"profile":"{{profile}}"}]}""";

        // Act
        var parsed = PlexImportMappingParser.Parse(good);
        var broken = PlexImportMappingParser.Parse("{\"roots\":[{\"plex\":\"/p\"}]}");
        var garbage = PlexImportMappingParser.Parse("nope");

        // Assert
        parsed.Value.Roots.Should().Equal(new PlexRootMapping("/p", "/s"));
        parsed.Value.Accounts.Should().Contain(4, profile);
        broken.IsFailure.Should().BeTrue();
        garbage.IsFailure.Should().BeTrue();
    }
}
