// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Bogus;
using Stratos.Core.Accounts;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Playback;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Database.Testing;

/// <summary>
/// Valid, random Core entities for database tests (testing.md "Test Data"). Every entity comes through its own
/// <c>Create</c> factory, so a test gets exactly what the domain allows. Identifiers are UUIDv7, as in production.
/// </summary>
public static class TestDataFactory
{
    private static readonly Faker _faker = new();

    /// <summary>Creates a local library root with a unique location.</summary>
    /// <returns>The root.</returns>
    public static LibraryRoot CreateLibraryRoot() =>
        LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, $"/media/{_faker.Random.Guid():N}").Value;

    /// <summary>Creates a library with the given number of roots.</summary>
    /// <param name="rootCount">How many roots the library gets.</param>
    /// <param name="mediaType">The media type of the library.</param>
    /// <param name="name">The name; unique and random when omitted.</param>
    /// <param name="content">What the library holds (only a video library has content; films when omitted).</param>
    /// <returns>The library.</returns>
    public static Library CreateLibrary(int rootCount = 1, MediaType mediaType = MediaType.Video, string? name = null, LibraryContent? content = null) =>
        Library.Create(
            Guid.CreateVersion7(),
            name ?? $"{_faker.Commerce.Department()} {_faker.Random.Guid():N}",
            mediaType,
            Enumerable.Range(0, rootCount).Select(_ => CreateLibraryRoot()).ToArray(),
            "stratos.plugin.video",
            Now(),
            content: mediaType == MediaType.Video ? content ?? LibraryContent.Films : null).Value;

    /// <summary>Creates a content rating.</summary>
    /// <returns>The rating.</returns>
    public static ContentRating CreateContentRating() =>
        ContentRating.Create(_faker.PickRandom("US", "DE", "HR", "GB"), _faker.PickRandom("PG", "PG-13", "FSK 12", "R"), _faker.Random.Int(0, 18)).Value;

    /// <summary>Creates an item of a library, optionally inside a root and under a parent.</summary>
    /// <param name="libraryId">The library the item belongs to.</param>
    /// <param name="rootId">The root the item lies in; the item then gets a path relative to it.</param>
    /// <param name="parentId">The parent item, such as a series for an episode.</param>
    /// <param name="withRating">Whether the item carries a content rating.</param>
    /// <param name="title">The title; random when omitted.</param>
    /// <param name="withExternalIds">Whether the item carries identifiers at metadata providers.</param>
    /// <returns>The item.</returns>
    public static MediaItem CreateMediaItem(
        Guid libraryId,
        Guid? rootId = null,
        Guid? parentId = null,
        bool withRating = false,
        string? title = null,
        bool withExternalIds = false) =>
        MediaItem.Create(
            Guid.CreateVersion7(),
            libraryId,
            ItemKind.Movie,
            title ?? _faker.Lorem.Sentence(3).TrimEnd('.'),
            Now(),
            parentId,
            year: _faker.Date.Past(30).Year,
            rootId: rootId,
            path: rootId is null ? null : $"{_faker.System.DirectoryPath().TrimStart('/')}/{_faker.Random.Guid():N}.mkv",
            durationMs: _faker.Random.Long(60_000, 10_800_000),
            externalIds: withExternalIds ? ExternalIds.Create(new Dictionary<string, string> { ["tmdb"] = "603", ["imdb"] = "tt0133093" }).Value : null,
            ratings: withRating ? [CreateContentRating()] : null).Value;

    /// <summary>Creates a media stream with the given position in its item.</summary>
    /// <param name="index">The stream index within the item.</param>
    /// <returns>The stream.</returns>
    public static MediaStream CreateMediaStream(int index = 0) =>
        MediaStream.Create(index, MediaStreamKind.Video, "h264", width: 1920, height: 1080, frameRate: 24).Value;

    /// <summary>Creates item details with every VID-08.1 field set, lists included.</summary>
    /// <returns>The details.</returns>
    public static MediaItemDetails CreateMediaItemDetails() => MediaItemDetails.Create(
        releaseDate: new DateOnly(1999, 3, 31),
        firstAirDate: new DateOnly(2008, 1, 20),
        lastAirDate: new DateOnly(2013, 9, 29),
        seriesStatus: "ended",
        originalLanguage: "en",
        edition: "Director's Cut",
        popularity: 41.5,
        voteCount: 9000,
        productionCountries: ["US", "DE"],
        studios: ["Warner Bros.", "Village Roadshow"],
        networks: ["AMC"],
        keywords: ["simulation", "virtual reality"]).Value;

    /// <summary>Creates a profile.</summary>
    /// <param name="isAccountAdmin">Whether the profile is an account admin.</param>
    /// <returns>The profile.</returns>
    public static Profile CreateProfile(bool isAccountAdmin = false) =>
        Profile.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), $"{_faker.Name.FirstName()} {_faker.Random.Guid():N}", Now(), isAccountAdmin: isAccountAdmin).Value;

    /// <summary>Creates an account with an admin profile and the given number of further profiles.</summary>
    /// <param name="extraProfiles">How many profiles besides the admin profile the account gets.</param>
    /// <param name="ratingCountry">The account's rating country, if it has one.</param>
    /// <param name="hasAllLibraries">Whether the account sees every library; most tests need that and do not care.</param>
    /// <returns>The account.</returns>
    public static Account CreateAccount(int extraProfiles = 0, string? ratingCountry = null, bool hasAllLibraries = true) =>
        Account.Create(
            Guid.CreateVersion7(),
            $"{_faker.Random.Guid():N}@example.test",
            "$argon2id$v=19$m=65536,t=3,p=4$" + _faker.Random.Hash(22),
            isServerAdmin: false,
            maxConcurrentStreams: 2,
            ratingCountry: ratingCountry,
            profiles: Enumerable.Range(0, extraProfiles).Select(_ => CreateProfile()).Prepend(CreateProfile(isAccountAdmin: true)).ToArray(),
            Now(),
            hasAllLibraries: hasAllLibraries).Value;

    /// <summary>Creates the playback state of a profile for an item.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="mediaItemId">The item.</param>
    /// <returns>The state.</returns>
    public static PlaybackState CreatePlaybackState(Guid profileId, Guid mediaItemId) =>
        PlaybackState.Create(profileId, mediaItemId, _faker.Random.Long(0, 7_200_000), false, Now()).Value;

    // A fixed whole-second instant: a database round trip must not depend on sub-second digits or the clock.
    private static DateTimeOffset Now() => new(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);
}
