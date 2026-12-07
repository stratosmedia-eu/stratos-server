// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Ebooks.Queries;

/// <summary>Reads visible, unfinished ebook positions for Continue reading.</summary>
public interface IEbookReadingQueries
{
    /// <summary>Lists a profile's visible EPUB and unfinished PDF positions, newest first.</summary>
    /// <param name="profileId">The profile asking.</param>
    /// <param name="limit">The most books to return.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>At most <paramref name="limit"/> visible books with reading progress.</returns>
    Task<IReadOnlyList<EbookContinueReadingItem>> ListContinueReadingAsync(Guid profileId, int limit, CancellationToken cancellationToken = default);
}
