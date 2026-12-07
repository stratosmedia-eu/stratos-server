// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Video.Metadata.Tmdb;
using Stratos.Plugin.Video.People;
using Stratos.Sdk.Items;

namespace Stratos.Plugin.Video.Tests.People;

/// <summary>Tests for <see cref="TmdbCreditsMapper"/>: every cast and crew member is kept, each with its job (VID-08.2b).</summary>
public sealed class TmdbCreditsMapperTests
{
    /// <summary>Verifies that a film with 53 cast and 299 crew keeps all of them, with directors, writers and other crew in their parts.</summary>
    [Fact]
    public void Map_FilmWith53CastAnd299Crew_KeepsAll()
    {
        // Arrange
        var itemId = Guid.CreateVersion7();
        var cast = Enumerable.Range(1, 53).Select(index => new TmdbCastMember { Id = index, Name = $"Actor {index}", Character = $"Role {index}", Order = index }).ToArray();
        var crew = new List<TmdbCrewMember>
        {
            new() { Id = 1000, Name = "Dir One", Job = "Director", Department = "Directing" },
            new() { Id = 1001, Name = "Writer One", Job = "Screenplay", Department = "Writing" },
        };
        crew.AddRange(Enumerable.Range(2000, 297).Select(index => new TmdbCrewMember { Id = index, Name = $"Crew {index}", Job = index % 2 == 0 ? "Editor" : "Director of Photography", Department = index % 2 == 0 ? "Editing" : "Camera" }));
        var credits = new TmdbCredits { Cast = cast, Crew = crew };

        // Act
        var people = TmdbCreditsMapper.Map(itemId, credits, "https://image.tmdb.org/t/p/");

        // Assert
        people.Should().HaveCount(53 + 299);
        people.Count(person => person.Kind == PersonKind.Actor).Should().Be(53);
        people.Count(person => person.Kind == PersonKind.Director).Should().Be(1);
        people.Count(person => person.Kind == PersonKind.Writer).Should().Be(1);
        people.Count(person => person.Kind == PersonKind.Crew).Should().Be(297);
        people.Where(person => person.Kind == PersonKind.Crew).Should().Contain(person => person.Job == "Editor" && person.Department == "Editing");
        people.Single(person => person.Kind == PersonKind.Writer).Role.Should().Be("Screenplay");
        people.Select(person => person.Ordinal).Should().Equal(Enumerable.Range(0, 352));
    }
}
