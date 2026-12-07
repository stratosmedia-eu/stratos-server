// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.People;
using Stratos.Plugin.Video.People;
using Stratos.Plugin.Video.Tests.Metadata.Tmdb;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;
using static Stratos.Plugin.Video.Tests.Metadata.Tmdb.FakeTmdbHandler;

namespace Stratos.Plugin.Video.Tests.People;

/// <summary>Tests for the cast and crew of films and series (VID-07): the mapping of TMDb credits and the scan stage that stores them.</summary>
public sealed class VideoPeopleTests
{
    private const string Credits = """
        {"id": 900003,
         "cast": [
           {"id": 11, "name": "Second Actor", "character": "Mara", "order": 1, "profile_path": "/b.jpg"},
           {"id": 10, "name": "First Actor", "character": "Jon", "order": 0, "profile_path": "/a.jpg"},
           {"id": 12, "name": "No Picture", "character": "", "order": 2, "profile_path": null},
           {"id": 10, "name": "First Actor", "character": "Jon (voice)", "order": 3, "profile_path": "/a.jpg"}],
         "crew": [
           {"id": 20, "name": "Dir One", "job": "Director", "profile_path": "/d.jpg"},
           {"id": 21, "name": "Writer Two", "job": "Story", "profile_path": null},
           {"id": 22, "name": "Writer One", "job": "Screenplay", "profile_path": null},
           {"id": 23, "name": "Gaffer", "job": "Gaffer", "profile_path": null}]}
        """;

    private static readonly DateTimeOffset _now = new(2026, 10, 18, 9, 0, 0, TimeSpan.Zero);

    private readonly IItemPeopleStore _store = Substitute.For<IItemPeopleStore>();
    private readonly Library _library;

    /// <summary>Creates a video library.</summary>
    public VideoPeopleTests()
    {
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, "/media/films").Value;
        _library = Library.Create(Guid.CreateVersion7(), "Films", MediaType.Video, [root], VideoPlugin.PluginId, _now, content: LibraryContent.Films).Value;
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies the mapping: actors by billing order without repeats, then directors, then writers in the order of their credit, then every other crew member (VID-08.2b), and a picture only where TMDb has one.</summary>
    [Fact]
    public void Map_Credits_AreOrderedAndKeepEveryCrewMember()
    {
        // Arrange
        var credits = System.Text.Json.JsonSerializer.Deserialize<Stratos.Plugin.Video.Metadata.Tmdb.TmdbCredits>(Credits, Stratos.Plugin.Video.Metadata.Tmdb.TmdbJson.Options)!;
        var item = Guid.CreateVersion7();

        // Act
        var people = TmdbCreditsMapper.Map(item, credits, "https://img.test/t/p/");

        // Assert
        people.Select(person => (person.Ordinal, person.Kind, person.Name, person.Role)).Should().Equal(
            (0, PersonKind.Actor, "First Actor", "Jon"),
            (1, PersonKind.Actor, "Second Actor", "Mara"),
            (2, PersonKind.Actor, "No Picture", null),
            (3, PersonKind.Director, "Dir One", null),
            (4, PersonKind.Writer, "Writer One", "Screenplay"),
            (5, PersonKind.Writer, "Writer Two", "Story"),
            (6, PersonKind.Crew, "Gaffer", null));
        people[0].ImageUrl.Should().Be("https://img.test/t/p/w185/a.jpg");
        people[0].SourceId.Should().Be(10);
        people[2].ImageUrl.Should().BeNull();
    }

    /// <summary>Verifies that the stage reads the credits of a film with a TMDb identifier and stores them, and does not ask again once people are stored.</summary>
    [Fact]
    public async Task RunAsync_FilmWithTmdbId_StoresThePeopleOnce()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("movie/900003/credits", () => JsonText(Credits));
        var film = Film();
        var stage = new VideoPeopleStage([], host.Client, _store);
        _store.ListAsync(film.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ItemPerson>>([]), Task.FromResult<IReadOnlyList<ItemPerson>>([new ItemPerson(film.Id, 0, PersonKind.Actor, "X", null, null, null)]));

        // Act
        var first = await stage.RunAsync(_library, film, Cancel);
        var second = await stage.RunAsync(_library, film, Cancel);

        // Assert
        first.IsSuccess.Should().BeTrue();
        second.IsSuccess.Should().BeTrue();
        await _store.Received(1).ReplaceAsync(film.Id, Arg.Is<IReadOnlyList<ItemPerson>>(people => people.Count == 7), Arg.Any<CancellationToken>());
        host.Handler.Requests.Should().ContainSingle(request => request.PathAndQuery.Contains("movie/900003/credits", StringComparison.Ordinal));
    }

    /// <summary>Verifies that TMDb not knowing the title, and an item that is not a film or series, end the stage without storing anything.</summary>
    [Fact]
    public async Task RunAsync_NotFoundOrEpisode_StoresNothing()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("movie/900003/credits", Status(System.Net.HttpStatusCode.NotFound));
        var stage = new VideoPeopleStage([], host.Client, _store);
        _store.ListAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ItemPerson>>([]));
        var episode = MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Episode, "Pilot", _now).Value;

        // Act
        var missing = await stage.RunAsync(_library, Film(), Cancel);
        var skipped = await stage.RunAsync(_library, episode, Cancel);

        // Assert
        missing.IsSuccess.Should().BeTrue();
        skipped.IsSuccess.Should().BeTrue();
        await _store.DidNotReceive().ReplaceAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyList<ItemPerson>>(), Arg.Any<CancellationToken>());
    }

    private MediaItem Film() =>
        MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Movie, "Lantern Keepers 2", _now, year: 2021, rootId: _library.Roots[0].Id, path: "LK2/LK2.mkv")
            .Value.WithExternalId("tmdb", "900003").Value;
}
