// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Subtitles;

/// <summary>Stores the subtitle files found next to items (SUB-01). Both database providers implement it.</summary>
public interface IExternalSubtitleStore
{
    /// <summary>Lists the subtitle files of an item, ordered by path.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The files; empty when there are none.</returns>
    Task<IReadOnlyList<ExternalSubtitle>> ListAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Replaces all subtitle files of an item with the ones the scan found.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="subtitles">The files; each must belong to <paramref name="itemId"/>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the files are stored.</returns>
    /// <exception cref="ArgumentException">Thrown when a file belongs to another item.</exception>
    Task ReplaceAsync(Guid itemId, IReadOnlyList<ExternalSubtitle> subtitles, CancellationToken cancellationToken = default);
}
