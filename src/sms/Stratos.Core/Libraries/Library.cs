// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Libraries;

/// <summary>
/// A named collection of one media type, made of one or more roots. The aggregate root for its
/// <see cref="LibraryRoot"/> list.
/// </summary>
/// <remarks>
/// Immutable. <see cref="Create"/> is the only way to get an instance, so a library always satisfies
/// its rules; a change creates a new instance with the same <see cref="Entity.Id"/>.
/// </remarks>
public sealed class Library : Entity
{
    /// <summary>The largest number of characters in a library name.</summary>
    public const int MaxNameLength = 100;

    /// <summary>The largest number of characters in a plugin identifier.</summary>
    public const int MaxPluginIdLength = 128;

    private Library(
        Guid id,
        string name,
        MediaType mediaType,
        IReadOnlyList<LibraryRoot> roots,
        string pluginId,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        LibraryContent? content,
        Guid? ownerAccountId)
        : base(id)
    {
        Name = name;
        MediaType = mediaType;
        Roots = roots;
        PluginId = pluginId;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
        Content = content;
        OwnerAccountId = ownerAccountId;
    }

    /// <summary>Gets the display name. Unique on the server (the repository reports a clash).</summary>
    public string Name { get; }

    /// <summary>Gets the media type of every item in the library. It never changes.</summary>
    public MediaType MediaType { get; }

    /// <summary>
    /// Gets the roots the library reads its files from. At least one, none of them twice, and none inside another (a
    /// file is in one root of its library). Roots of different libraries may overlap, except with a home-video library's
    /// (<see cref="CheckPrivateRoots"/>).
    /// </summary>
    public IReadOnlyList<LibraryRoot> Roots { get; }

    /// <summary>
    /// Gets what the library holds (GLOSSARY: library content). Films and series are for video libraries; every other
    /// media type has no video content value.
    /// </summary>
    public LibraryContent? Content { get; }

    /// <summary>
    /// Gets the account a home-video library belongs to (HOMEVID): only its profiles see the library until it shares it.
    /// Set exactly when <see cref="Content"/> is <see cref="LibraryContent.HomeVideos"/>.
    /// </summary>
    public Guid? OwnerAccountId { get; }

    /// <summary>Gets a value indicating whether the library is private to its owner unless shared (home videos).</summary>
    public bool IsPrivate => Content == LibraryContent.HomeVideos;

    /// <summary>Gets the identifier of the plugin that resolves and describes the items of this library.</summary>
    public string PluginId { get; }

    /// <summary>Gets when the library was created, in UTC.</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>Gets when the library last changed, in UTC.</summary>
    public DateTimeOffset UpdatedAt { get; }

    /// <summary>Creates a library, new or from stored data.</summary>
    /// <param name="id">The identifier of the library.</param>
    /// <param name="name">The display name. Surrounding white space is removed.</param>
    /// <param name="mediaType">The media type of the library.</param>
    /// <param name="roots">The roots the library reads its files from.</param>
    /// <param name="pluginId">The identifier of the plugin that handles the library.</param>
    /// <param name="createdAt">When the library was created.</param>
    /// <param name="updatedAt">When the library last changed. Defaults to <paramref name="createdAt"/>.</param>
    /// <param name="content">What the library holds. Only a video library can be <c>Films</c>, <c>Series</c>, or <c>HomeVideos</c>.</param>
    /// <param name="ownerAccountId">The owning account: required for <c>HomeVideos</c>, refused for any other content.</param>
    /// <returns>
    /// The library, or <see cref="LibraryErrors.NameInvalid"/>, <see cref="LibraryErrors.PluginIdInvalid"/>,
    /// <see cref="LibraryErrors.RootRequired"/>, <see cref="LibraryErrors.RootDuplicate"/>, <see cref="LibraryErrors.RootNested"/>, or
    /// <see cref="LibraryErrors.ContentInvalid"/>, or <see cref="LibraryErrors.OwnerInvalid"/>.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="id"/> is the empty GUID or <paramref name="updatedAt"/> is earlier than <paramref name="createdAt"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="mediaType"/> is not a defined value.</exception>
    public static Result<Library> Create(
        Guid id,
        string? name,
        MediaType mediaType,
        IEnumerable<LibraryRoot>? roots,
        string? pluginId,
        DateTimeOffset createdAt,
        DateTimeOffset? updatedAt = null,
        LibraryContent? content = null,
        Guid? ownerAccountId = null)
    {
        DomainRules.RequireId(id, nameof(id));
        if (!Enum.IsDefined(mediaType))
        {
            throw new ArgumentOutOfRangeException(nameof(mediaType), mediaType, "Unknown media type.");
        }

        if (mediaType == MediaType.Video && content is null)
        {
            return LibraryErrors.ContentRequired;
        }

        if ((content is { } specified && !Enum.IsDefined(specified))
            || (mediaType == MediaType.Video) != (content is not null))
        {
            return LibraryErrors.ContentInvalid;
        }

        // A private library has an owner, and only a private library has one.
        if ((content == LibraryContent.HomeVideos) != (ownerAccountId is { } owner && owner != Guid.Empty))
        {
            return LibraryErrors.OwnerInvalid;
        }

        var (created, updated) = DomainRules.NormalizeTimestamps(createdAt, updatedAt, nameof(updatedAt));

        var validName = DomainRules.NormalizeText(name, MaxNameLength);
        if (validName is null)
        {
            return LibraryErrors.NameInvalid;
        }

        var validPluginId = DomainRules.NormalizeText(pluginId, MaxPluginIdLength);
        if (validPluginId is null || validPluginId.Any(char.IsWhiteSpace))
        {
            return LibraryErrors.PluginIdInvalid;
        }

        LibraryRoot[] rootList = [.. roots ?? []];
        if (rootList.Length == 0)
        {
            return LibraryErrors.RootRequired;
        }

        var distinctIds = rootList.Select(root => root.Id).Distinct().Count();
        if (distinctIds != rootList.Length)
        {
            return LibraryErrors.RootDuplicate;
        }

        return CheckOverlap(rootList) ?? (Result<Library>)new Library(id, validName, mediaType, rootList, validPluginId, created, updated, content, ownerAccountId);
    }

    /// <summary>
    /// Checks this library's roots against the other libraries: a home-video library shares no folder with any other
    /// library, in either direction (the same place, or one inside the other).
    /// </summary>
    /// <param name="others">Every library of the server; this library itself is skipped by its identifier.</param>
    /// <returns><c>null</c> when nothing overlaps, else <see cref="LibraryErrors.RootPrivate"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="others"/> is <c>null</c>.</exception>
    public Error? CheckPrivateRoots(IEnumerable<Library> others)
    {
        ArgumentNullException.ThrowIfNull(others);
        foreach (var other in others)
        {
            if (other.Id == Id || (!IsPrivate && !other.IsPrivate))
            {
                continue;
            }

            foreach (var mine in Roots)
            {
                foreach (var theirs in other.Roots)
                {
                    if (mine.Kind == theirs.Kind
                        && (RootLocation.AreSame(mine.Kind, mine.Location, theirs.Location)
                            || RootLocation.Contains(mine.Kind, mine.Location, theirs.Location)
                            || RootLocation.Contains(mine.Kind, theirs.Location, mine.Location)))
                    {
                        return LibraryErrors.RootPrivate;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Finds two roots of the list that are one place, or one inside the other (LIB-02.1).</summary>
    private static Error? CheckOverlap(LibraryRoot[] roots)
    {
        for (var i = 0; i < roots.Length; i++)
        {
            for (var j = i + 1; j < roots.Length; j++)
            {
                var (left, right) = (roots[i], roots[j]);
                if (left.Kind != right.Kind)
                {
                    continue;
                }

                if (RootLocation.AreSame(left.Kind, left.Location, right.Location))
                {
                    return LibraryErrors.RootDuplicate;
                }

                if (RootLocation.Contains(left.Kind, left.Location, right.Location) || RootLocation.Contains(right.Kind, right.Location, left.Location))
                {
                    return LibraryErrors.RootNested;
                }
            }
        }

        return null;
    }
}
