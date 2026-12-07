// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Metadata;

/// <summary>One stored answer of an outside metadata provider (GAPS #10, VID-02.8).</summary>
/// <param name="Provider">The provider, for example <c>tmdb</c>.</param>
/// <param name="RequestKey">The request, without any key or token.</param>
/// <param name="Body">The answer as the provider sent it, or <c>null</c> when the provider said it does not know.</param>
/// <param name="FetchedAt">When the provider answered.</param>
/// <param name="NextRefreshAt">The date after which the answer is fetched again.</param>
public sealed record StoredProviderResponse(string Provider, string RequestKey, string? Body, DateTimeOffset FetchedAt, DateTimeOffset NextRefreshAt);

/// <summary>
/// Keeps answers of outside metadata providers across restarts, each with its own staggered refresh date (D-08), so a
/// restart does not fetch a whole library again and no answer outlives the provider's cache limit.
/// </summary>
public interface IProviderResponseStore
{
    /// <summary>Gets the stored answer of a request.</summary>
    /// <param name="provider">The provider.</param>
    /// <param name="requestKey">The request.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The row, due or not (the caller compares <see cref="StoredProviderResponse.NextRefreshAt"/>), or <c>null</c> when none is stored.</returns>
    Task<StoredProviderResponse?> GetAsync(string provider, string requestKey, CancellationToken cancellationToken = default);

    /// <summary>Stores an answer, replacing an older one for the same request.</summary>
    /// <param name="response">The answer.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the answer is stored.</returns>
    Task SetAsync(StoredProviderResponse response, CancellationToken cancellationToken = default);

    /// <summary>Removes the answers of a provider that were fetched before a date.</summary>
    /// <param name="provider">The provider.</param>
    /// <param name="fetchedBefore">The oldest fetch time that stays.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The number of rows removed.</returns>
    Task<int> DeleteFetchedBeforeAsync(string provider, DateTimeOffset fetchedBefore, CancellationToken cancellationToken = default);
}
