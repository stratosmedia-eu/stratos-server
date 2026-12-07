// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Migration.Plex;

/// <summary>Reads the Stratos side of an import: the items and profiles to match against (a query, not the domain).</summary>
public interface IImportTargetQueries
{
    /// <summary>Lists the video items an import can match: films, series, seasons and episodes.</summary>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>The items, with every file they have.</returns>
    Task<IReadOnlyList<ImportTargetItem>> ListVideoItemsAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists the profile identifiers.</summary>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>All profile IDs.</returns>
    Task<IReadOnlyList<Guid>> ListProfileIdsAsync(CancellationToken cancellationToken = default);
}

/// <summary>An item of Stratos as the importer sees it.</summary>
/// <param name="Id">The item.</param>
/// <param name="Kind">The kind key (<c>movie</c>, <c>series</c>, <c>season</c>, <c>episode</c>).</param>
/// <param name="ParentId">The parent item.</param>
/// <param name="IndexNumber">The season or episode number.</param>
/// <param name="IndexNumberEnd">The last episode number of a multi-episode file.</param>
/// <param name="ExternalIds">Provider keys to IDs.</param>
/// <param name="Files">The files of the item.</param>
public sealed record ImportTargetItem(
    Guid Id,
    string Kind,
    Guid? ParentId,
    int? IndexNumber,
    int? IndexNumberEnd,
    IReadOnlyDictionary<string, string> ExternalIds,
    IReadOnlyList<ImportTargetFile> Files);

/// <summary>A file of a Stratos item.</summary>
/// <param name="RootLocation">The location of the library root.</param>
/// <param name="Path">The path relative to the root.</param>
/// <param name="SizeBytes">The size in bytes.</param>
public sealed record ImportTargetFile(string RootLocation, string Path, long SizeBytes);
