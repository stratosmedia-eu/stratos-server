// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Items.Queries;
using Stratos.Plugin.Ebooks.Data;
using Stratos.Plugin.Ebooks.Model;
using Stratos.Plugin.Ebooks.Queries;
using Stratos.Sdk;

namespace Stratos.Plugin.Ebooks.Tests.Queries;

/// <summary>Exercises <see cref="EbookReadingQueries"/>.</summary>
public sealed class EbookReadingQueriesTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 25, 12, 0, 0, TimeSpan.Zero);
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that Continue reading returns progress for visible book items with CFI and percentage.</summary>
    [Fact]
    public async Task ListContinueReadingAsync_ValidBooks_ReturnsMappedProgress()
    {
        // Arrange
        var store = Substitute.For<IEbookStore>();
        var items = Substitute.For<IItemBrowseQueries>();
        var queries = new EbookReadingQueries(store, items);

        var profileId = Guid.CreateVersion7();
        var book1Id = Guid.CreateVersion7();
        var book2Id = Guid.CreateVersion7();

        var progressList = new List<EbookReadingProgress>
        {
            new(profileId, book1Id, "epubcfi(/6/4[chapter1]!/4/2/2:10)", 35.5m, Now.AddMinutes(-5)),
            new(profileId, book2Id, null, 72.0m, Now.AddMinutes(-10)),
        };

        store.ListContinueReadingAsync(profileId, 10, Cancel).Returns(progressList);

        items.GetAsync(book1Id, profileId, Cancel).Returns(CreateBrowseItem(book1Id, ItemKind.Book, "Epub Book"));
        items.GetAsync(book2Id, profileId, Cancel).Returns(CreateBrowseItem(book2Id, ItemKind.Book, "Pdf Book"));

        // Act
        var result = await queries.ListContinueReadingAsync(profileId, 10, Cancel);

        // Assert
        result.Should().HaveCount(2);

        result[0].Item.Id.Should().Be(book1Id);
        result[0].Cfi.Should().Be("epubcfi(/6/4[chapter1]!/4/2/2:10)");
        result[0].Percentage.Should().Be(35.5m);

        result[1].Item.Id.Should().Be(book2Id);
        result[1].Cfi.Should().BeNull();
        result[1].Percentage.Should().Be(72.0m);
    }

    /// <summary>Verifies that items that are not books or inaccessible are filtered out.</summary>
    [Fact]
    public async Task ListContinueReadingAsync_NonBookOrHiddenItems_AreOmitted()
    {
        // Arrange
        var store = Substitute.For<IEbookStore>();
        var items = Substitute.For<IItemBrowseQueries>();
        var queries = new EbookReadingQueries(store, items);

        var profileId = Guid.CreateVersion7();
        var validBookId = Guid.CreateVersion7();
        var movieItemId = Guid.CreateVersion7();
        var hiddenItemId = Guid.CreateVersion7();

        var progressList = new List<EbookReadingProgress>
        {
            new(profileId, movieItemId, null, 50.0m, Now.AddMinutes(-1)),
            new(profileId, hiddenItemId, "epubcfi(/6/2)", 20.0m, Now.AddMinutes(-2)),
            new(profileId, validBookId, "epubcfi(/6/4)", 15.0m, Now.AddMinutes(-3)),
        };

        store.ListContinueReadingAsync(profileId, 10, Cancel).Returns(progressList);

        items.GetAsync(movieItemId, profileId, Cancel).Returns(CreateBrowseItem(movieItemId, ItemKind.Movie, "Not A Book"));
        items.GetAsync(hiddenItemId, profileId, Cancel).Returns((BrowseItem?)null);
        items.GetAsync(validBookId, profileId, Cancel).Returns(CreateBrowseItem(validBookId, ItemKind.Book, "Valid Book"));

        // Act
        var result = await queries.ListContinueReadingAsync(profileId, 10, Cancel);

        // Assert
        result.Should().ContainSingle();
        result[0].Item.Id.Should().Be(validBookId);
    }

    /// <summary>Verifies that when limit is reached, query stops reading items.</summary>
    [Fact]
    public async Task ListContinueReadingAsync_StopsAtLimit()
    {
        // Arrange
        var store = Substitute.For<IEbookStore>();
        var items = Substitute.For<IItemBrowseQueries>();
        var queries = new EbookReadingQueries(store, items);

        var profileId = Guid.CreateVersion7();
        var book1Id = Guid.CreateVersion7();
        var book2Id = Guid.CreateVersion7();
        var book3Id = Guid.CreateVersion7();

        var progressList = new List<EbookReadingProgress>
        {
            new(profileId, book1Id, "epubcfi(/6/2)", 10.0m, Now.AddMinutes(-1)),
            new(profileId, book2Id, null, 20.0m, Now.AddMinutes(-2)),
            new(profileId, book3Id, null, 30.0m, Now.AddMinutes(-3)),
        };

        store.ListContinueReadingAsync(profileId, 2, Cancel).Returns(progressList);

        items.GetAsync(book1Id, profileId, Cancel).Returns(CreateBrowseItem(book1Id, ItemKind.Book, "B1"));
        items.GetAsync(book2Id, profileId, Cancel).Returns(CreateBrowseItem(book2Id, ItemKind.Book, "B2"));

        // Act
        var result = await queries.ListContinueReadingAsync(profileId, limit: 2, Cancel);

        // Assert
        result.Should().HaveCount(2);
        await items.DidNotReceive().GetAsync(book3Id, profileId, Cancel);
    }

    private static BrowseItem CreateBrowseItem(Guid id, ItemKind kind, string title) =>
        new()
        {
            Id = id,
            LibraryId = Guid.CreateVersion7(),
            MediaType = MediaType.Ebook,
            Kind = kind,
            Title = title,
            SortTitle = title,
            DateAdded = Now,
            DateModified = Now,
        };
}
