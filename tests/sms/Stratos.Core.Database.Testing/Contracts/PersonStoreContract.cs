// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Accounts;
using Stratos.Core.Items.Queries;
using Stratos.Core.People;
using Stratos.Sdk.Items;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IPersonStore"/> must have on every database provider (VID-08.2c): a fetched record comes back whole,
/// a person is visible through a credit in an item the profile may see only (the visibility filter, D-13), and the filmography pages through visible credits only.
/// Each provider's test project derives one class.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class PersonStoreContract(TestDatabase database) : RepositoryContract(database)
{
    /// <summary>Verifies that a saved record comes back with every field, and that the fetch time is kept.</summary>
    [Fact]
    public async Task SaveRecordAsync_ThenGet_RoundTripsTheRecord()
    {
        // Arrange
        var store = await GetAsync<IPersonStore>();
        var person = await SeedPersonAsync("Round Trip Example", 501);
        var fetched = new PersonRecord(
            person,
            "Round Trip Example",
            "A short biography.",
            new DateOnly(1970, 3, 9),
            new DateOnly(2020, 11, 2),
            "Zagreb, Croatia",
            "Acting",
            new Dictionary<string, string> { ["tmdb"] = "501", ["imdb"] = "nm0000001" },
            ["https://social.example/rt"],
            new DateTimeOffset(2026, 10, 30, 12, 0, 0, TimeSpan.Zero));

        // Act
        await store.SaveRecordAsync(fetched, Cancel);
        var stored = await store.GetAsync(person, Cancel);

        // Assert
        stored.Should().NotBeNull();
        stored!.Biography.Should().Be("A short biography.");
        stored.BirthDate.Should().Be(new DateOnly(1970, 3, 9));
        stored.DeathDate.Should().Be(new DateOnly(2020, 11, 2));
        stored.Birthplace.Should().Be("Zagreb, Croatia");
        stored.MainDepartment.Should().Be("Acting");
        stored.ExternalIds.Should().BeEquivalentTo(fetched.ExternalIds);
        stored.SocialLinks.Should().Equal("https://social.example/rt");
        stored.FetchedAt.Should().Be(fetched.FetchedAt);
    }

    /// <summary>Verifies that a person is visible only through a credit in a library the profile may see, and that the filmography pages through visible credits only.</summary>
    [Fact]
    public async Task Credits_VisibilityAndPaging_FollowTheVisibilityFilter()
    {
        // Arrange
        var store = await GetAsync<IPersonStore>();
        var account = await SeedAccountAsync(extraProfiles: 0, hasAllLibraries: false);
        var profile = account.Profiles[0].Id;
        var visible = await SeedLibraryAsync();
        var hidden = await SeedLibraryAsync();
        var first = await SeedItemAsync(visible.Id);
        var second = await SeedItemAsync(visible.Id);
        var secret = await SeedItemAsync(hidden.Id);
        var people = await GetAsync<IItemPeopleStore>();
        await people.ReplaceAsync(first.Id, [new ItemPerson(first.Id, 0, PersonKind.Actor, "Paged Example", "Lead", 601, "https://image.example/portrait.jpg")], Cancel);
        await people.ReplaceAsync(second.Id, [new ItemPerson(second.Id, 0, PersonKind.Crew, "Paged Example", null, 601, null, "Editor", "Editing")], Cancel);
        await people.ReplaceAsync(secret.Id, [new ItemPerson(secret.Id, 0, PersonKind.Actor, "Paged Example", "Hidden", 601, null)], Cancel);
        var person = await SeedPersonAsync("Paged Example", 601);
        var access = await GetAsync<ILibraryAccessStore>();
        await access.ReplaceAsync(account.Id, [visible.Id], Cancel);
        var unseenPerson = await SeedPersonAsync("Hidden Only Example", 602, hidden.Id);

        // Act
        var seen = await store.HasVisibleCreditAsync(person, profile, Cancel);
        var unseen = await store.HasVisibleCreditAsync(unseenPerson, profile, Cancel);
        var (page, total) = await store.ListCreditsAsync(person, profile, offset: 1, limit: 1, Cancel);
        var (all, allTotal) = await store.ListCreditsAsync(person, profile, offset: 0, limit: 10, Cancel);
        var (search, peopleTotal) = await store.SearchAsync(profile, "pAGed", 0, 1, cancellationToken: Cancel);
        search.Should().ContainSingle().Which.Should().Match<PersonSearchHit>(hit =>
            hit.Id == person && hit.HasPortrait && hit.LibraryId == visible.Id && (hit.ItemId == first.Id || hit.ItemId == second.Id));
        peopleTotal.Should().Be(1);
        (await store.SearchAsync(profile, "%", 0, 1, cancellationToken: Cancel)).Total.Should().Be(0);
        (await store.SearchAsync(profile, null, 0, 1, personId: unseenPerson, cancellationToken: Cancel)).Items.Should().BeEmpty();
        var browse = await GetAsync<IItemBrowseQueries>();
        var tiles = await browse.QueryAsync(new BrowseQuery { ProfileId = profile, PersonIds = [person], Limit = 1 }, Cancel);
        tiles.TotalCount.Should().Be(2);
        tiles.Items.Should().ContainSingle();
        tiles.Items[0].LibraryId.Should().Be(visible.Id);
        await access.ReplaceAsync(account.Id, [], Cancel);
        var seenAfter = await store.HasVisibleCreditAsync(person, profile, Cancel);
        var (afterCredits, afterTotal) = await store.ListCreditsAsync(person, profile, offset: 0, limit: 10, Cancel);

        // Assert
        seen.Should().BeTrue();
        unseen.Should().BeFalse("every credit of this person is in a library the profile may not see");
        seenAfter.Should().BeFalse("taking the library away hides the person at once");
        afterCredits.Should().BeEmpty();
        afterTotal.Should().Be(0);
        total.Should().Be(2);
        page.Should().ContainSingle();
        allTotal.Should().Be(2);
        all.Select(credit => credit.Kind).Should().BeEquivalentTo([PersonKind.Actor, PersonKind.Crew]);
        all.Should().NotContain(credit => credit.ItemId == secret.Id, "a credit in a library the profile may not see is not listed");
    }

    private async Task<Guid> SeedPersonAsync(string name, long tmdb, Guid? libraryId = null)
    {
        var item = await SeedItemAsync(libraryId ?? (await SeedLibraryAsync()).Id);
        await (await GetAsync<IItemPeopleStore>()).ReplaceAsync(item.Id, [new ItemPerson(item.Id, 0, PersonKind.Actor, name, null, tmdb, null)], Cancel);
        await using var connection = await OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<Guid>("SELECT id FROM people WHERE name = @Name", new { Name = name });
    }
}
