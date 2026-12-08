// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Access;
using Stratos.Core.Collections;
using Stratos.Core.Collections.Commands;
using Stratos.Core.Collections.Queries;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Sdk;
using Stratos.Sdk.Collections;

namespace Stratos.Core.Tests.Collections;

/// <summary>Tests who may change which collection (COLL-01): the checks the command handlers share.</summary>
public sealed class CollectionCommandTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);
    private readonly ICollectionRepository _collections = Substitute.For<ICollectionRepository>();
    private readonly IMediaItemRepository _items = Substitute.For<IMediaItemRepository>();
    private readonly ICollectionQueries _queries = Substitute.For<ICollectionQueries>();
    private readonly IContentAccessPolicy _policy = Substitute.For<IContentAccessPolicy>();
    private readonly FixedTimeProvider _time = new(_now);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that only a server admin makes a server collection, and that a profile collection belongs to the asking profile.</summary>
    [Fact]
    public async Task Create_ServerCollection_OnlyForServerAdmins()
    {
        // Arrange
        var handler = new CreateCollectionHandler(_collections, _policy, new UuidV7Generator(_time), _time, _items);
        var profile = Guid.CreateVersion7();

        // Act
        var refused = await handler.HandleAsync(new CreateCollectionRequest("Star Wars", CollectionOwner.Server), new CollectionEditor(profile, false), Cancel);
        var server = await handler.HandleAsync(new CreateCollectionRequest("Star Wars", CollectionOwner.Server), new CollectionEditor(profile, true), Cancel);
        var own = await handler.HandleAsync(new CreateCollectionRequest("Mine"), new CollectionEditor(profile, true), Cancel);

        // Assert
        refused.Error.Should().Be(CollectionErrors.ServerAdminOnly);
        server.Value.IsServerCollection.Should().BeTrue();
        own.Value.ProfileId.Should().Be(profile);
        await _collections.Received(2).AddAsync(Arg.Any<Collection>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a title the profile may not see is refused as not found, and nothing is stored.</summary>
    [Fact]
    public async Task Create_HiddenTitle_IsNotFound()
    {
        // Arrange
        var handler = new CreateCollectionHandler(_collections, _policy, new UuidV7Generator(_time), _time, _items);
        var hidden = Guid.CreateVersion7();

        // Act
        var result = await handler.HandleAsync(new CreateCollectionRequest("Mine", ItemIds: [hidden]), new CollectionEditor(Guid.CreateVersion7(), false), Cancel);

        // Assert
        result.Error.Code.Should().Be("mediaItem.notFound");
        await _collections.DidNotReceive().AddAsync(Arg.Any<Collection>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Verifies the edit rules: another profile's collection is not found; a server collection the profile cannot see is not
    /// found; one it can see is forbidden; the owner and a server admin may change their own.
    /// </summary>
    [Fact]
    public async Task Delete_StrangerAndOwner_FollowsEditRules()
    {
        // Arrange
        var handler = new DeleteCollectionHandler(_collections, _queries);
        var owner = Guid.CreateVersion7();
        var stranger = Guid.CreateVersion7();
        var own = Stored(owner);
        var server = Stored(null);
        _collections.DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
        _queries.GetAsync(server.Id, stranger, false, Arg.Any<CancellationToken>()).Returns(new CollectionDto
        {
            Id = server.Id, Name = server.Name, SortName = server.SortName, Order = server.Order, Owner = CollectionOwner.Server, ItemCount = 1, DateCreated = _now, DateModified = _now,
        });

        // Act
        var foreign = await handler.HandleAsync(own.Id, new CollectionEditor(stranger, true), Cancel);
        var forbidden = await handler.HandleAsync(server.Id, new CollectionEditor(stranger, false), Cancel);
        var invisible = await handler.HandleAsync(server.Id, new CollectionEditor(owner, false), Cancel);
        var byOwner = await handler.HandleAsync(own.Id, new CollectionEditor(owner, false), Cancel);
        var byAdmin = await handler.HandleAsync(server.Id, new CollectionEditor(stranger, true), Cancel);
        var missing = await handler.HandleAsync(Guid.CreateVersion7(), new CollectionEditor(owner, true), Cancel);

        // Assert
        foreign.Error.Code.Should().Be("collection.notFound");
        forbidden.Error.Should().Be(CollectionErrors.ServerAdminOnly);
        invisible.Error.Code.Should().Be("collection.notFound");
        byOwner.IsSuccess.Should().BeTrue();
        byAdmin.IsSuccess.Should().BeTrue();
        missing.Error.Code.Should().Be("collection.notFound");
    }

    /// <summary>Verifies that reordering refuses a title the profile cannot see as not a member, so the answer reveals nothing about it.</summary>
    [Fact]
    public async Task Reorder_HiddenTitle_IsNotAMember()
    {
        // Arrange
        var owner = Guid.CreateVersion7();
        var collection = Stored(owner);
        Guid seen = Guid.CreateVersion7(), hidden = Guid.CreateVersion7();
        collection.AddItems([seen, hidden], null, isAutomatic: false, _now);
        _queries.ListItemIdsAsync(collection.Id, owner, Arg.Any<CancellationToken>()).Returns([seen]);
        _collections.UpdateAsync(collection, Arg.Any<CancellationToken>()).Returns(true);
        var handler = new ReorderCollectionItemsHandler(_collections, _queries, _time);

        // Act
        var refused = await handler.HandleAsync(collection.Id, new ReorderCollectionItemsRequest([hidden, seen]), new CollectionEditor(owner, false), Cancel);
        var done = await handler.HandleAsync(collection.Id, new ReorderCollectionItemsRequest([seen]), new CollectionEditor(owner, false), Cancel);

        // Assert
        refused.Error.Should().Be(CollectionErrors.NotMember(hidden));
        done.Value.Order.Should().Be(CollectionOrder.Manual);
    }

    /// <summary>Verifies adding, renaming and removing through their handlers for the owner.</summary>
    [Fact]
    public async Task AddUpdateRemove_Owner_StoresTheChange()
    {
        // Arrange
        var owner = Guid.CreateVersion7();
        var collection = Stored(owner);
        var film = Guid.CreateVersion7();
        _policy.CanSeeItemAsync(owner, film, Arg.Any<CancellationToken>()).Returns(true);
        _items.GetByIdAsync(film, Cancel).Returns(MediaItem.Create(film, Guid.CreateVersion7(), ItemKind.Movie, "Film", _now).Value);
        _collections.UpdateAsync(collection, Arg.Any<CancellationToken>()).Returns(true);
        var editor = new CollectionEditor(owner, false);

        // Act
        var added = await new AddCollectionItemsHandler(_collections, _queries, _policy, _time, _items).HandleAsync(collection.Id, new AddCollectionItemsRequest([film]), editor, Cancel);
        var afterAdd = added.Value.Items.Select(item => item.ItemId).ToArray();
        var renamed = await new UpdateCollectionHandler(_collections, _queries, _time).HandleAsync(collection.Id, new UpdateCollectionRequest("Renamed", CollectionOrder.Release), editor, Cancel);
        var removed = await new RemoveCollectionItemHandler(_collections, _queries, _time).HandleAsync(collection.Id, film, editor, Cancel);

        // Assert
        afterAdd.Should().Equal(film);
        renamed.Value.Name.Should().Be("Renamed");
        removed.IsSuccess.Should().BeTrue();
        collection.Items.Should().BeEmpty();
        await _collections.Received(3).UpdateAsync(collection, Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a playable file of a film cannot become a collection item.</summary>
    [Fact]
    public async Task CreateAndAdd_VisiblePart_RejectTheFileId()
    {
        var profile = Guid.CreateVersion7();
        var editor = new CollectionEditor(profile, false);
        var part = MediaItem.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), ItemKind.MoviePart, "Film", _now,
            Guid.CreateVersion7(), rootId: Guid.CreateVersion7(), path: "Film-cd2.mkv").Value;
        _items.GetByIdAsync(part.Id, Cancel).Returns(part);
        _policy.CanSeeItemAsync(profile, part.Id, Cancel).Returns(true);
        var collection = Stored(profile);

        var created = await new CreateCollectionHandler(_collections, _policy, new UuidV7Generator(_time), _time, _items)
            .HandleAsync(new CreateCollectionRequest("Mine", ItemIds: [part.Id]), editor, Cancel);
        var added = await new AddCollectionItemsHandler(_collections, _queries, _policy, _time, _items)
            .HandleAsync(collection.Id, new AddCollectionItemsRequest([part.Id]), editor, Cancel);

        created.Error.Should().Be(MediaItemErrors.NotFound(part.Id));
        added.Error.Should().Be(MediaItemErrors.NotFound(part.Id));
        collection.Items.Should().BeEmpty();
    }

    private Collection Stored(Guid? owner)
    {
        var collection = Collection.Create(Guid.CreateVersion7(), owner, "Stored", null, null, CollectionOrder.Release, null, _now).Value;
        _collections.GetByIdAsync(collection.Id, Arg.Any<CancellationToken>()).Returns(collection);
        return collection;
    }
}
