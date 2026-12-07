// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Results;
using Stratos.Sdk;

namespace Stratos.Core.Tests.Items;

/// <summary>Tests for the rules of <see cref="MediaItem"/>.</summary>
public sealed class MediaItemTests
{
    /// <summary>Verifies that an item with only the required values gets sensible defaults.</summary>
    [Fact]
    public void Create_RequiredValuesOnly_UsesDefaults()
    {
        // Arrange
        var id = Samples.NewId();
        var libraryId = Samples.NewId();

        // Act
        var item = MediaItem.Create(id, libraryId, ItemKind.Series, "  The Expanse ", Samples.Now).Value;

        // Assert
        item.Id.Should().Be(id);
        item.LibraryId.Should().Be(libraryId);
        item.Kind.Should().Be(ItemKind.Series);
        item.Title.Should().Be("The Expanse");
        item.SortTitle.Should().Be("The Expanse");
        item.ParentId.Should().BeNull();
        item.Year.Should().BeNull();
        item.RootId.Should().BeNull();
        item.Path.Should().BeNull();
        item.DurationMs.Should().BeNull();
        item.ExternalIds.Should().BeSameAs(ExternalIds.Empty);
        item.Ratings.Should().BeEmpty();
        item.DateAdded.Should().Be(Samples.Now);
        item.DateModified.Should().Be(Samples.Now);
    }

    /// <summary>Verifies that every optional value is kept.</summary>
    [Fact]
    public void Create_AllValues_KeepsThem()
    {
        // Arrange
        var parentId = Samples.NewId();
        var rootId = Samples.NewId();
        var externalIds = ExternalIds.Create([new("tmdb", "603")]).Value;
        ContentRating[] ratings = [Samples.Rating("US", "R", 17), Samples.Rating("DE", "FSK 16", 16)];
        var modified = Samples.Now.AddDays(1);

        // Act
        var item = MediaItem.Create(
            Samples.NewId(),
            Samples.NewId(),
            ItemKind.Movie,
            "The Matrix",
            Samples.Now,
            parentId: parentId,
            sortTitle: " Matrix ",
            year: 1999,
            rootId: rootId,
            path: "The Matrix (1999)/The Matrix.mkv",
            durationMs: 8_160_000,
            externalIds: externalIds,
            ratings: ratings,
            dateModified: modified).Value;

        // Assert
        item.ParentId.Should().Be(parentId);
        item.SortTitle.Should().Be("Matrix");
        item.Year.Should().Be(1999);
        item.RootId.Should().Be(rootId);
        item.Path.Should().Be("The Matrix (1999)/The Matrix.mkv");
        item.DurationMs.Should().Be(8_160_000);
        item.ExternalIds.Should().Be(externalIds);
        item.Ratings.Should().Equal(ratings);
        item.DateModified.Should().Be(modified);
    }

    /// <summary>Verifies that dates are stored in UTC whatever offset they arrive with.</summary>
    [Fact]
    public void Create_DatesWithOffset_StoresUtc()
    {
        // Arrange
        var added = new DateTimeOffset(2026, 10, 10, 14, 0, 0, TimeSpan.FromHours(2));

        // Act
        var item = Create(dateAdded: added).Value;

        // Assert
        item.DateAdded.Should().Be(added);
        item.DateAdded.Offset.Should().Be(TimeSpan.Zero);
        item.DateModified.Offset.Should().Be(TimeSpan.Zero);
    }

    /// <summary>Verifies that an item needs a real title.</summary>
    /// <param name="title">A missing, blank, or malformed title.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Bad\tTitle")]
    public void Create_InvalidTitle_ReturnsTitleInvalid(string? title)
    {
        // Act
        var result = Create(title: title);

        // Assert
        result.Error.Should().Be(MediaItemErrors.TitleInvalid);
    }

    /// <summary>Verifies the length limit of a title: the limit itself passes, one more fails.</summary>
    [Fact]
    public void Create_TitleAtAndOverLimit_AcceptsOnlyTheLimit()
    {
        // Act
        var atLimit = Create(title: new string('a', MediaItem.MaxTitleLength));
        var overLimit = Create(title: new string('a', MediaItem.MaxTitleLength + 1));

        // Assert
        atLimit.IsSuccess.Should().BeTrue();
        overLimit.Error.Should().Be(MediaItemErrors.TitleInvalid);
    }

    /// <summary>Verifies that a sort title, when given, must be a real text.</summary>
    [Fact]
    public void Create_BlankSortTitle_ReturnsSortTitleInvalid()
    {
        // Act
        var result = Create(sortTitle: "  ");

        // Assert
        result.Error.Should().Be(MediaItemErrors.SortTitleInvalid);
    }

    /// <summary>Verifies the range of the year: 1 and 9999 pass, anything outside fails.</summary>
    /// <param name="year">The year to check.</param>
    /// <param name="isValid">Whether the year is inside the range.</param>
    [Theory]
    [InlineData(1, true)]
    [InlineData(9999, true)]
    [InlineData(0, false)]
    [InlineData(-44, false)]
    [InlineData(10000, false)]
    public void Create_YearAtBoundaries_AcceptsOnlyTheRange(int year, bool isValid)
    {
        // Act
        var result = Create(year: year);

        // Assert
        result.IsSuccess.Should().Be(isValid);
        if (!isValid)
        {
            result.Error.Should().Be(MediaItemErrors.YearInvalid);
        }
    }

    /// <summary>Verifies that clean relative paths are accepted exactly as given, odd file names included.</summary>
    /// <param name="path">A clean path relative to a root.</param>
    [Theory]
    [InlineData("movie.mkv")]
    [InlineData("Show/Season 01/S01E01.mkv")]
    [InlineData(" leading space/file..name.mkv")]
    [InlineData("...hidden/file.mkv")]
    [InlineData(@"back\slash on linux.mkv")]
    public void Create_CleanRelativePath_KeepsItUnchanged(string path)
    {
        // Act
        var result = Create(rootId: Samples.NewId(), path: path);

        // Assert
        result.Value.Path.Should().Be(path);
    }

    /// <summary>Verifies that a path cannot be absolute, leave its root, or contain empty segments (security.md).</summary>
    /// <param name="path">A path that is not a clean relative path.</param>
    [Theory]
    [InlineData("")]
    [InlineData("/etc/passwd")]
    [InlineData("../other-library/movie.mkv")]
    [InlineData("Show/../../etc/passwd")]
    [InlineData("Show/./S01E01.mkv")]
    [InlineData("Show//S01E01.mkv")]
    [InlineData("Show/")]
    public void Create_UnsafePath_ReturnsPathInvalid(string path)
    {
        // Act
        var result = Create(rootId: Samples.NewId(), path: path);

        // Assert
        result.Error.Should().Be(MediaItemErrors.PathInvalid);
    }

    /// <summary>Verifies that a path cannot contain a NUL character.</summary>
    [Fact]
    public void Create_PathWithNulCharacter_ReturnsPathInvalid()
    {
        // Act
        var result = Create(rootId: Samples.NewId(), path: "Show/S01\0E01.mkv");

        // Assert
        result.Error.Should().Be(MediaItemErrors.PathInvalid);
    }

    /// <summary>Verifies the length limit of a path.</summary>
    [Fact]
    public void Create_PathOverLimit_ReturnsPathInvalid()
    {
        // Act
        var result = Create(rootId: Samples.NewId(), path: new string('a', MediaItem.MaxPathLength + 1));

        // Assert
        result.Error.Should().Be(MediaItemErrors.PathInvalid);
    }

    /// <summary>Verifies that a duration of zero passes and a negative one fails.</summary>
    [Fact]
    public void Create_DurationAtBoundary_RejectsOnlyNegative()
    {
        // Act
        var zero = Create(durationMs: 0);
        var negative = Create(durationMs: -1);

        // Assert
        zero.Value.DurationMs.Should().Be(0);
        negative.Error.Should().Be(MediaItemErrors.DurationInvalid);
    }

    /// <summary>
    /// Verifies the index number rules: zero (the specials) and a range pass; a negative number, an end below the
    /// start, and an end without a start fail.
    /// </summary>
    /// <param name="start">The index number.</param>
    /// <param name="end">The last number of the range.</param>
    /// <param name="valid">Whether the combination is accepted.</param>
    [Theory]
    [InlineData(0, null, true)]
    [InlineData(3, null, true)]
    [InlineData(1, 1, true)]
    [InlineData(1, 2, true)]
    [InlineData(-1, null, false)]
    [InlineData(2, 1, false)]
    [InlineData(null, 2, false)]
    public void Create_IndexNumbers_AcceptsOnlyNonNegativeOrderedRanges(int? start, int? end, bool valid)
    {
        // Act
        var result = Create(indexNumber: start, indexNumberEnd: end);

        // Assert
        result.IsSuccess.Should().Be(valid);
        if (valid)
        {
            result.Value.IndexNumber.Should().Be(start);
            result.Value.IndexNumberEnd.Should().Be(end);
        }
        else
        {
            result.Error.Should().Be(MediaItemErrors.IndexNumberInvalid);
        }
    }

    /// <summary>Verifies that an item has at most one rating per country (DECISIONS.md D-13).</summary>
    [Fact]
    public void Create_TwoRatingsForOneCountry_ReturnsRatingDuplicateCountry()
    {
        // Act
        var result = Create(ratings: [Samples.Rating("US", "PG-13", 13), Samples.Rating("us", "TV-14", 14)]);

        // Assert
        result.Error.Should().Be(MediaItemErrors.RatingDuplicateCountry);
    }

    /// <summary>Verifies that the list of ratings cannot be changed through the array it was created from.</summary>
    [Fact]
    public void Create_RatingsArrayChangedAfterwards_KeepsItsOwnCopy()
    {
        // Arrange
        var original = Samples.Rating("US", "PG-13", 13);
        ContentRating[] ratings = [original];
        var item = Create(ratings: ratings).Value;

        // Act
        ratings[0] = Samples.Rating("US", "R", 17);

        // Assert
        item.Ratings.Should().Equal(original);
    }

    /// <summary>Verifies that identifiers are required and that an item cannot be its own parent.</summary>
    [Fact]
    public void Create_InvalidIdentifiers_Throws()
    {
        // Arrange
        var id = Samples.NewId();

        // Act
        var emptyId = () => MediaItem.Create(Guid.Empty, Samples.NewId(), ItemKind.Movie, "T", Samples.Now);
        var emptyLibrary = () => MediaItem.Create(id, Guid.Empty, ItemKind.Movie, "T", Samples.Now);
        var emptyParent = () => MediaItem.Create(id, Samples.NewId(), ItemKind.Movie, "T", Samples.Now, parentId: Guid.Empty);
        var ownParent = () => MediaItem.Create(id, Samples.NewId(), ItemKind.Movie, "T", Samples.Now, parentId: id);
        var emptyRoot = () => MediaItem.Create(id, Samples.NewId(), ItemKind.Movie, "T", Samples.Now, rootId: Guid.Empty, path: "a.mkv");

        // Assert
        emptyId.Should().Throw<ArgumentException>().WithParameterName("id");
        emptyLibrary.Should().Throw<ArgumentException>().WithParameterName("libraryId");
        emptyParent.Should().Throw<ArgumentException>().WithParameterName("parentId");
        ownParent.Should().Throw<ArgumentException>().WithParameterName("parentId");
        emptyRoot.Should().Throw<ArgumentException>().WithParameterName("rootId");
    }

    /// <summary>Verifies that a stored item needs a known kind.</summary>
    [Fact]
    public void Create_UnknownKind_Throws()
    {
        // Act
        var unknown = () => MediaItem.Create(Samples.NewId(), Samples.NewId(), ItemKind.Unknown, "T", Samples.Now);
        var unset = () => MediaItem.Create(Samples.NewId(), Samples.NewId(), default, "T", Samples.Now);

        // Assert
        unknown.Should().Throw<ArgumentException>().WithParameterName("kind");
        unset.Should().Throw<ArgumentException>().WithParameterName("kind");
    }

    /// <summary>Verifies that a root and a path come together or not at all.</summary>
    [Fact]
    public void Create_RootWithoutPathOrPathWithoutRoot_Throws()
    {
        // Act
        var rootOnly = () => Create(rootId: Samples.NewId());
        var pathOnly = () => Create(path: "movie.mkv");

        // Assert
        rootOnly.Should().Throw<ArgumentException>().WithParameterName("path");
        pathOnly.Should().Throw<ArgumentException>().WithParameterName("path");
    }

    /// <summary>Verifies that an item cannot change before it was added.</summary>
    [Fact]
    public void Create_ModifiedBeforeAdded_Throws()
    {
        // Act
        var act = () => Create(dateModified: Samples.Now.AddSeconds(-1));

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("dateModified");
    }

    private static Result<MediaItem> Create(
        string? title = "The Matrix",
        string? sortTitle = null,
        int? year = null,
        Guid? rootId = null,
        string? path = null,
        long? durationMs = null,
        IEnumerable<ContentRating>? ratings = null,
        DateTimeOffset? dateAdded = null,
        DateTimeOffset? dateModified = null,
        int? indexNumber = null,
        int? indexNumberEnd = null) =>
        MediaItem.Create(
            Samples.NewId(),
            Samples.NewId(),
            ItemKind.Movie,
            title,
            dateAdded ?? Samples.Now,
            sortTitle: sortTitle,
            year: year,
            rootId: rootId,
            path: path,
            durationMs: durationMs,
            ratings: ratings,
            dateModified: dateModified,
            indexNumber: indexNumber,
            indexNumberEnd: indexNumberEnd);
}
