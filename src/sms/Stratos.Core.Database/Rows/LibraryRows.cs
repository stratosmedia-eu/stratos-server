// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Database.Rows;

/// <summary>
/// A row of <c>libraries</c>. The database providers read rows into it and write statements from it, so the
/// mapping between rows, entities, and read models is written once; each provider keeps its own SQL.
/// </summary>
public sealed class LibraryRow
{
    /// <summary>Gets or sets the library identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public required string Name { get; set; }

    /// <summary>Gets or sets the media type as stored (<see cref="EnumText"/>).</summary>
    public required string MediaType { get; set; }

    /// <summary>Gets or sets the content as stored (<see cref="EnumText"/>).</summary>
    public required string Content { get; set; }

    /// <summary>Gets or sets the identifier of the plugin that serves the library.</summary>
    public required string PluginId { get; set; }

    /// <summary>Gets or sets the account a home-video library belongs to, or <c>null</c>.</summary>
    public Guid? OwnerAccountId { get; set; }

    /// <summary>Gets or sets when the library was created.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets when the library was last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Describes a library for a write statement.</summary>
    /// <param name="library">The library.</param>
    /// <returns>The row.</returns>
    public static LibraryRow From(Library library)
    {
        ArgumentNullException.ThrowIfNull(library);
        return new()
        {
            Id = library.Id,
            Name = library.Name,
            MediaType = EnumText.ToText(library.MediaType),
            // Until LIB-07.2 gives every media type a content value, the non-video row uses Films as a storage
            // placeholder. The domain and API expose no video content for those libraries.
            Content = EnumText.ToText(library.Content ?? LibraryContent.Films),
            PluginId = library.PluginId,
            OwnerAccountId = library.OwnerAccountId,
            CreatedAt = library.CreatedAt,
            UpdatedAt = library.UpdatedAt,
        };
    }

    /// <summary>Rebuilds the library. A row that breaks a rule is corrupt data, so this throws.</summary>
    /// <param name="roots">The rows of the library's roots.</param>
    /// <returns>The library.</returns>
    public Library ToEntity(IEnumerable<LibraryRootRow> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        return Library.Create(
            Id,
            Name,
            EnumText.Parse<MediaType>(MediaType),
            roots.Select(root => root.ToEntity()),
            PluginId,
            CreatedAt,
            UpdatedAt,
            ParseContent(),
            OwnerAccountId).Value;
    }

    /// <summary>Builds the read model of the library.</summary>
    /// <param name="roots">The rows of the library's roots.</param>
    /// <returns>The read model.</returns>
    public LibraryDto ToDto(IEnumerable<LibraryRootRow> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var rootRows = roots.ToArray();
        return new(
            Id,
            Name,
            EnumText.Parse<MediaType>(MediaType),
            CreatedAt,
            UpdatedAt,
            [.. rootRows.Select(root => new LibraryRootDto(EnumText.Parse<StorageKind>(root.Kind), root.Location, root.Id, root.OfflineSince, root.LastSeenAt, root.LastScanAt, HasCredentials: root.CredentialsRef is not null))],
            LastScanAt: rootRows.Max(root => root.LastScanAt),
            Content: ParseContent(),
            OwnerAccountId: OwnerAccountId,
            CoverUrl: $"/api/v1/libraries/{Id:D}/cover",
            IconUrl: $"/api/v1/libraries/{Id:D}/icon");
    }

    private LibraryContent? ParseContent() => EnumText.Parse<MediaType>(MediaType) == Stratos.Sdk.MediaType.Video
        ? EnumText.Parse<LibraryContent>(Content)
        : null;
}

/// <summary>A row of <c>library_roots</c>. The reachability columns are read by the queries only; the scanner writes them.</summary>
public sealed class LibraryRootRow
{
    /// <summary>Gets or sets the root identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the identifier of the library the root belongs to.</summary>
    public Guid LibraryId { get; set; }

    /// <summary>Gets or sets the storage kind as stored (<see cref="EnumText"/>).</summary>
    public required string Kind { get; set; }

    /// <summary>Gets or sets the location.</summary>
    public required string Location { get; set; }

    /// <summary>Gets or sets the reference of the root's stored logon, or <c>null</c> (<c>credentials_ref</c>).</summary>
    public string? CredentialsRef { get; set; }

    /// <summary>Gets or sets since when the root is offline, or <c>null</c>. Read by the queries only (NSRC-05).</summary>
    public DateTimeOffset? OfflineSince { get; set; }

    /// <summary>Gets or sets when a scan last reached the root, or <c>null</c>. Read by the queries only (NSRC-05).</summary>
    public DateTimeOffset? LastSeenAt { get; set; }

    /// <summary>Gets or sets when the last scan of the whole root finished, or <c>null</c>. Read by the queries only (GAPS #49).</summary>
    public DateTimeOffset? LastScanAt { get; set; }

    /// <summary>Describes a root for a write statement.</summary>
    /// <param name="libraryId">The identifier of the library the root belongs to.</param>
    /// <param name="root">The root.</param>
    /// <returns>The row.</returns>
    public static LibraryRootRow From(Guid libraryId, LibraryRoot root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return new() { Id = root.Id, LibraryId = libraryId, Kind = EnumText.ToText(root.Kind), Location = root.Location, CredentialsRef = root.CredentialsRef };
    }

    /// <summary>Rebuilds the root. A row that breaks a rule is corrupt data, so this throws.</summary>
    /// <returns>The root.</returns>
    public LibraryRoot ToEntity() => LibraryRoot.Create(Id, EnumText.Parse<StorageKind>(Kind), Location).Value with { CredentialsRef = CredentialsRef };
}
