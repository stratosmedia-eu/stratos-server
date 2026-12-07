// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using Stratos.Core.Results;
using Stratos.Sdk.Collections;

namespace Stratos.Core.Collections;

/// <summary>
/// A collection (COLL-01, GLOSSARY: collection): a named group of titles from any library and media type, owned by the
/// server or by one profile. An aggregate: it guards its own name rules, its members (each once, at most
/// <see cref="MaxItems"/>, in order), and the titles removed by hand from an automatic collection.
/// </summary>
/// <remarks>
/// The members are stored whatever the asking profile may see; reads filter them (DECISIONS.md D-13). Changing the order
/// by hand makes the order <see cref="CollectionOrder.Manual"/>.
/// </remarks>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "'Collection' is the domain term (GLOSSARY, COLL epic, API); the type is a group of titles, not a .NET collection type.")]
public sealed class Collection : Entity
{
    /// <summary>The longest name and sort name.</summary>
    public const int MaxNameLength = 200;

    /// <summary>The longest description.</summary>
    public const int MaxOverviewLength = 10_000;

    /// <summary>The most titles a collection holds.</summary>
    public const int MaxItems = 5_000;

    private readonly List<CollectionItem> _items;
    private readonly List<CollectionExclusion> _exclusions;

    /// <summary>Initializes a collection as it is stored. The values must already follow the rules (<see cref="Create"/>).</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="profileId">The owning profile, or <c>null</c> for a server collection.</param>
    /// <param name="name">The name.</param>
    /// <param name="sortName">The name it is sorted by.</param>
    /// <param name="overview">The description, or <c>null</c>.</param>
    /// <param name="order">The order of its titles.</param>
    /// <param name="source">Where an automatic collection comes from, or <c>null</c>.</param>
    /// <param name="dateCreated">When it was created.</param>
    /// <param name="dateModified">When it last changed.</param>
    /// <param name="items">The members in order.</param>
    /// <param name="exclusions">The titles removed by hand from an automatic collection.</param>
    /// <exception cref="ArgumentException">
    /// Thrown when the identifier is empty, a text breaks its rule, a server-only source is set on a profile collection, a
    /// title appears twice, or the timestamps are out of order.
    /// </exception>
    public Collection(
        Guid id,
        Guid? profileId,
        string name,
        string sortName,
        string? overview,
        CollectionOrder order,
        CollectionSource? source,
        DateTimeOffset dateCreated,
        DateTimeOffset dateModified,
        IEnumerable<CollectionItem> items,
        IEnumerable<CollectionExclusion> exclusions)
        : base(id)
    {
        DomainRules.RequireId(id, nameof(id));
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(exclusions);
        if (DomainRules.NormalizeText(name, MaxNameLength) != name || DomainRules.NormalizeText(sortName, MaxNameLength) != sortName)
        {
            throw new ArgumentException("The name or sort name breaks its rule. Validate it with Create first.", nameof(name));
        }

        if (overview is not null && NormalizeOverview(overview) != overview)
        {
            throw new ArgumentException("The description breaks its rule. Validate it with Create first.", nameof(overview));
        }

        if (source is not null && profileId is not null)
        {
            throw new ArgumentException("Only a server collection is automatic.", nameof(source));
        }

        _items = [.. items];
        if (_items.DistinctBy(item => item.ItemId).Count() != _items.Count)
        {
            throw new ArgumentException("A title is in a collection at most once.", nameof(items));
        }

        _exclusions = [.. exclusions];
        (DateCreated, DateModified) = DomainRules.NormalizeTimestamps(dateCreated, dateModified, nameof(dateModified));
        ProfileId = profileId;
        Name = name;
        SortName = sortName;
        Overview = overview;
        Order = order;
        Source = source;
    }

    /// <summary>Gets the owning profile, or <c>null</c> for a server collection.</summary>
    public Guid? ProfileId { get; }

    /// <summary>Gets whether the server owns the collection.</summary>
    public bool IsServerCollection => ProfileId is null;

    /// <summary>Gets the name.</summary>
    public string Name { get; private set; }

    /// <summary>Gets the name it is sorted by.</summary>
    public string SortName { get; private set; }

    /// <summary>Gets the description, or <c>null</c>.</summary>
    public string? Overview { get; private set; }

    /// <summary>Gets the order of its titles.</summary>
    public CollectionOrder Order { get; private set; }

    /// <summary>Gets where an automatic collection comes from, or <c>null</c> for one made by hand.</summary>
    public CollectionSource? Source { get; }

    /// <summary>Gets when it was created.</summary>
    public DateTimeOffset DateCreated { get; }

    /// <summary>Gets when it last changed.</summary>
    public DateTimeOffset DateModified { get; private set; }

    /// <summary>Gets the members in order.</summary>
    public IReadOnlyList<CollectionItem> Items => _items;

    /// <summary>Gets the titles removed by hand from an automatic collection.</summary>
    public IReadOnlyList<CollectionExclusion> Exclusions => _exclusions;

    /// <summary>Makes a new, empty collection from what a person typed.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="profileId">The owning profile, or <c>null</c> for a server collection.</param>
    /// <param name="name">The name.</param>
    /// <param name="sortName">The sort name; the name when <c>null</c>.</param>
    /// <param name="overview">The description, or <c>null</c>.</param>
    /// <param name="order">The order of its titles.</param>
    /// <param name="source">Where an automatic collection comes from (server collections only), or <c>null</c>.</param>
    /// <param name="now">The moment.</param>
    /// <returns>
    /// The collection, or <see cref="CollectionErrors.NameInvalid"/>, <see cref="CollectionErrors.SortNameInvalid"/>, or
    /// <see cref="CollectionErrors.OverviewInvalid"/>.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when a source is given for a profile collection.</exception>
    public static Result<Collection> Create(
        Guid id,
        Guid? profileId,
        string? name,
        string? sortName,
        string? overview,
        CollectionOrder order,
        CollectionSource? source,
        DateTimeOffset now)
    {
        var fields = ValidateFields(name, sortName, overview);
        if (fields.IsFailure)
        {
            return fields.Error;
        }

        var (validName, validSortName, validOverview) = fields.Value;
        return new Collection(id, profileId, validName, validSortName, validOverview, order, source, now, now, [], []);
    }

    /// <summary>Changes the collection's own fields.</summary>
    /// <param name="name">The name.</param>
    /// <param name="sortName">The sort name; the name when <c>null</c>.</param>
    /// <param name="overview">The description, or <c>null</c> for none.</param>
    /// <param name="order">The order of its titles.</param>
    /// <param name="now">The moment.</param>
    /// <returns>
    /// Success, or <see cref="CollectionErrors.NameInvalid"/>, <see cref="CollectionErrors.SortNameInvalid"/>, or
    /// <see cref="CollectionErrors.OverviewInvalid"/>; nothing changes on failure.
    /// </returns>
    public Result Update(string? name, string? sortName, string? overview, CollectionOrder order, DateTimeOffset now)
    {
        var fields = ValidateFields(name, sortName, overview);
        if (fields.IsFailure)
        {
            return fields.Error;
        }

        (Name, SortName, Overview) = fields.Value;
        Order = order;
        Touch(now);
        return Result.Success();
    }

    /// <summary>
    /// Adds titles at a position. Titles already in the collection stay where they are; a title added by hand is no longer
    /// excluded from automation.
    /// </summary>
    /// <param name="itemIds">The titles, in order.</param>
    /// <param name="index">Where they go among the current titles (0 to <see cref="Items"/>.Count); at the end when <c>null</c>.</param>
    /// <param name="isAutomatic">Whether automation adds them (COLL-02).</param>
    /// <param name="now">The moment.</param>
    /// <returns>Success, or <see cref="CollectionErrors.IndexInvalid"/> or <see cref="CollectionErrors.TooManyItems"/>; nothing changes on failure.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="itemIds"/> is <c>null</c>.</exception>
    public Result AddItems(IReadOnlyList<Guid> itemIds, int? index, bool isAutomatic, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var at = index ?? _items.Count;
        if (at < 0 || at > _items.Count)
        {
            return CollectionErrors.IndexInvalid;
        }

        var present = _items.Select(item => item.ItemId).ToHashSet();
        CollectionItem[] added = [.. itemIds.Where(present.Add).Select(itemId => new CollectionItem(itemId, isAutomatic, now.ToUniversalTime()))];
        if (_items.Count + added.Length > MaxItems)
        {
            return CollectionErrors.TooManyItems;
        }

        if (added.Length == 0)
        {
            return Result.Success();
        }

        _items.InsertRange(at, added);
        if (!isAutomatic)
        {
            var addedIds = added.Select(item => item.ItemId).ToHashSet();
            _exclusions.RemoveAll(exclusion => addedIds.Contains(exclusion.ItemId));
        }

        Touch(now);
        return Result.Success();
    }

    /// <summary>Removes a title by hand. From an automatic collection, the title is also excluded, so automation does not add it back.</summary>
    /// <param name="itemId">The title.</param>
    /// <param name="now">The moment.</param>
    /// <returns>Success, or <see cref="CollectionErrors.NotMember"/>.</returns>
    public Result RemoveItem(Guid itemId, DateTimeOffset now) => RemoveItems([itemId], now);

    /// <summary>Removes the given titles by hand. Automatic collections exclude the removed titles from future runs.</summary>
    /// <param name="itemIds">The titles to remove.</param>
    /// <param name="now">The moment.</param>
    /// <returns>Success, or <see cref="CollectionErrors.NotMember"/> if any supplied title is absent.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="itemIds"/> is <c>null</c>.</exception>
    public Result RemoveItems(IReadOnlyList<Guid> itemIds, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var present = _items.Select(item => item.ItemId).ToHashSet();
        foreach (var itemId in itemIds)
        {
            if (!present.Contains(itemId))
            {
                return CollectionErrors.NotMember(itemId);
            }
        }

        if (itemIds.Count == 0)
        {
            return Result.Success();
        }

        var removing = itemIds.ToHashSet();
        _items.RemoveAll(item => removing.Contains(item.ItemId));
        if (Source is not null)
        {
            var excluded = _exclusions.Select(exclusion => exclusion.ItemId).ToHashSet();
            _exclusions.AddRange(removing.Where(excluded.Add).Select(itemId => new CollectionExclusion(itemId, now.ToUniversalTime())));
        }

        Touch(now);
        return Result.Success();
    }

    /// <summary>
    /// Sets the order by hand: the named titles first, in the given order, then the others in the order they had (titles the
    /// person cannot see keep their relative place this way). The collection's order becomes <see cref="CollectionOrder.Manual"/>.
    /// </summary>
    /// <param name="itemIds">Titles of the collection in their new order.</param>
    /// <param name="now">The moment.</param>
    /// <returns>Success, or <see cref="CollectionErrors.OrderInvalid"/> or <see cref="CollectionErrors.NotMember"/>; nothing changes on failure.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="itemIds"/> is <c>null</c>.</exception>
    public Result Reorder(IReadOnlyList<Guid> itemIds, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Distinct().Count() != itemIds.Count)
        {
            return CollectionErrors.OrderInvalid;
        }

        var byId = _items.ToDictionary(item => item.ItemId);
        foreach (var itemId in itemIds)
        {
            if (!byId.ContainsKey(itemId))
            {
                return CollectionErrors.NotMember(itemId);
            }
        }

        var named = itemIds.ToHashSet();
        CollectionItem[] reordered = [.. itemIds.Select(itemId => byId[itemId]), .. _items.Where(item => !named.Contains(item.ItemId))];
        _items.Clear();
        _items.AddRange(reordered);
        Order = CollectionOrder.Manual;
        Touch(now);
        return Result.Success();
    }

    private static Result<(string Name, string SortName, string? Overview)> ValidateFields(string? name, string? sortName, string? overview)
    {
        if (DomainRules.NormalizeText(name, MaxNameLength) is not { } validName)
        {
            return CollectionErrors.NameInvalid;
        }

        var validSortName = sortName is null ? validName : DomainRules.NormalizeText(sortName, MaxNameLength);
        if (validSortName is null)
        {
            return CollectionErrors.SortNameInvalid;
        }

        string? validOverview = null;
        if (overview is not null && (validOverview = NormalizeOverview(overview)) is null)
        {
            return CollectionErrors.OverviewInvalid;
        }

        return (validName, validSortName, validOverview);
    }

    // A description may have line breaks and tabs, unlike a name.
    private static string? NormalizeOverview(string overview)
    {
        var text = overview.Trim();
        return text.Length is 0 or > MaxOverviewLength || text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')) ? null : text;
    }

    private void Touch(DateTimeOffset now)
    {
        var utc = now.ToUniversalTime();
        DateModified = utc > DateModified ? utc : DateModified;
    }
}
