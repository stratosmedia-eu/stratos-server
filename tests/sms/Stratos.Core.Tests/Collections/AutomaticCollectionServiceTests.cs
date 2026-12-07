// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Collections;
using Stratos.Core.Ids;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Sdk;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests.Collections;

/// <summary>Tests for <see cref="AutomaticCollectionService"/> (COLL-02): when a collection is made, what a rerun and a person's edits change.</summary>
public sealed class AutomaticCollectionServiceTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private readonly ICollectionAutomationStore _store = Substitute.For<ICollectionAutomationStore>();
    private readonly FakeRepository _collections = new();
    private readonly FakeSource _source = new();
    private readonly IImageIngestor _ingestor = Substitute.For<IImageIngestor>();
    private readonly FixedTimeProvider _time = new(_now);
    private readonly Library _library;

    /// <summary>Initializes the service with a video library whose switches are on, from two titles.</summary>
    public AutomaticCollectionServiceTests()
    {
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, "/media/films").Value;
        _library = Library.Create(Guid.CreateVersion7(), "Films", MediaType.Video, [root], "video", _now, content: LibraryContent.Films).Value;
        _store.GetSettingsAsync(_library.Id, Arg.Any<CancellationToken>()).Returns(new LibraryCollectionSettings(true, 2, false));
        _ingestor.IngestAsync(Arg.Any<Guid>(), Arg.Any<ImageType>(), Arg.Any<int>(), Arg.Any<ImageSource>(), Arg.Any<Guid?>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Success(new ItemImage(call.ArgAt<Guid>(0), call.ArgAt<ImageType>(1), 0, ImageSource.Remote, null, call.ArgAt<string>(5), "tag", "LEHV6nWB2yk8pyo0adR*.7kCMdnj", 600, 900, _now)));
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private AutomaticCollectionService Service() => new([_source], _store, _collections, _ingestor, new UuidV7Generator(_time), _time);

    /// <summary>Verifies that a group with enough titles makes one server collection with those titles, marked automatic, with the source's name and its artwork stored.</summary>
    [Fact]
    public async Task ReconcileAsync_GroupWithEnoughTitles_CreatesTheCollectionOnce()
    {
        // Arrange
        var films = new[] { Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7() };
        _source.Groups = [new CollectionGroup("86066", films)];
        _source.Description = new CollectionDescription("Minions Collection", "Little yellow helpers", "https://image.example/p.jpg", "https://image.example/b.jpg");

        // Act
        var first = await Service().ReconcileAsync(_library, Cancel);
        var second = await Service().ReconcileAsync(_library, Cancel);

        // Assert
        first.Should().Be(1);
        second.Should().Be(0, "nothing is left to add");
        var collection = _collections.All.Should().ContainSingle().Subject;
        collection.Name.Should().Be("Minions Collection");
        collection.IsServerCollection.Should().BeTrue();
        collection.Source.Should().Be(new CollectionSource(CollectionSource.TmdbCollection, "86066"));
        collection.Order.Should().Be(CollectionOrder.Release);
        collection.Items.Select(item => item.ItemId).Should().BeEquivalentTo(films);
        collection.Items.Should().OnlyContain(item => item.IsAutomatic);
        _source.Described.Should().Equal("86066");
        await _store.Received(1).ReplaceImagesAsync(collection.Id, Arg.Is<IReadOnlyList<ItemImage>>(images => images.Count == 2), Cancel);
    }

    /// <summary>Verifies the thresholds and switches: too few titles, the switch off, a library without settings, and a source that cannot describe a collection yet make nothing.</summary>
    [Fact]
    public async Task ReconcileAsync_TooFewTitlesSwitchOffOrNoDescription_CreatesNothing()
    {
        // Arrange
        _source.Groups = [new CollectionGroup("1", [Guid.CreateVersion7()])];
        _source.Description = new CollectionDescription("Alone", null, null, null);

        // Act
        var tooFew = await Service().ReconcileAsync(_library, Cancel);
        _source.Groups = [new CollectionGroup("2", [Guid.CreateVersion7(), Guid.CreateVersion7()])];
        _source.Description = null;
        var undescribed = await Service().ReconcileAsync(_library, Cancel);
        _source.Description = new CollectionDescription("Two", null, null, null);
        _store.GetSettingsAsync(_library.Id, Arg.Any<CancellationToken>()).Returns(new LibraryCollectionSettings(false, 2, false));
        var off = await Service().ReconcileAsync(_library, Cancel);
        _store.GetSettingsAsync(_library.Id, Arg.Any<CancellationToken>()).Returns((LibraryCollectionSettings?)null);
        var gone = await Service().ReconcileAsync(_library, Cancel);

        // Assert
        (tooFew + undescribed + off + gone).Should().Be(0);
        _collections.All.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies a person's edits: a title removed by hand does not come back, a title added by hand and a rename stay, and
    /// a new title of the group is added at the end.
    /// </summary>
    [Fact]
    public async Task ReconcileAsync_AfterHandEdits_KeepsThemAndAddsNewTitles()
    {
        // Arrange
        var (a, b, c, d, extra) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        _source.Groups = [new CollectionGroup("7", [a, b, c])];
        _source.Description = new CollectionDescription("Original", null, null, null);
        await Service().ReconcileAsync(_library, Cancel);
        var collection = _collections.All.Single();
        collection.RemoveItem(b, _now).IsSuccess.Should().BeTrue();
        collection.AddItems([extra], null, isAutomatic: false, _now).IsSuccess.Should().BeTrue();
        collection.Update("My name", null, "Mine", CollectionOrder.Manual, _now).IsSuccess.Should().BeTrue();
        _source.Groups = [new CollectionGroup("7", [a, b, c, d])];

        // Act
        var changed = await Service().ReconcileAsync(_library, Cancel);

        // Assert
        changed.Should().Be(1);
        var after = _collections.All.Single();
        after.Name.Should().Be("My name");
        after.Order.Should().Be(CollectionOrder.Manual);
        after.Items.Select(item => item.ItemId).Should().Equal(a, c, extra, d);
        after.Exclusions.Select(each => each.ItemId).Should().Equal(b);
    }

    private sealed class FakeSource : ICollectionSource
    {
        public IReadOnlyList<CollectionGroup> Groups { get; set; } = [];

        public CollectionDescription? Description { get; set; }

        public List<string> Described { get; } = [];

        public string Kind => CollectionSource.TmdbCollection;

        public bool Applies(Library library) => true;

        public Task<IReadOnlyList<CollectionGroup>> ListGroupsAsync(Library library, CancellationToken cancellationToken = default) => Task.FromResult(Groups);

        public Task<CollectionDescription?> DescribeAsync(string key, CancellationToken cancellationToken = default)
        {
            Described.Add(key);
            return Task.FromResult(Description);
        }
    }

    private sealed class FakeRepository : ICollectionRepository
    {
        private readonly List<Collection> _all = [];

        public IReadOnlyList<Collection> All => _all;

        public Task<Collection?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_all.FirstOrDefault(each => each.Id == id));

        public Task<Collection?> FindBySourceAsync(CollectionSource source, CancellationToken cancellationToken = default) =>
            Task.FromResult(_all.FirstOrDefault(each => each.Source == source));

        public Task AddAsync(Collection collection, CancellationToken cancellationToken = default)
        {
            _all.Add(collection);
            return Task.CompletedTask;
        }

        public Task<bool> UpdateAsync(Collection collection, CancellationToken cancellationToken = default) => Task.FromResult(_all.Contains(collection));

        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_all.RemoveAll(each => each.Id == id) > 0);
    }
}
