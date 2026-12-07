// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Access;

/// <summary>
/// The one visibility filter (DECISIONS.md D-13, AUTH-05.2): what a profile may see. The item queries apply the same rule
/// inside their SQL; this interface answers single questions, such as before playback.
/// </summary>
/// <remarks>
/// Phase 1 rule: the profile's account sees every library (<c>Account.HasAllLibraries</c>) or the libraries the server
/// admin chose for it. PROF adds rating groups, exemptions and block lists behind the same methods, so callers do not
/// change. An unknown profile sees nothing.
/// </remarks>
public interface IContentAccessPolicy
{
    /// <summary>Tells whether a profile may see an item.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the item exists and the profile may see it; <c>false</c> also for an item that does not exist.</returns>
    Task<bool> CanSeeItemAsync(Guid profileId, Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Tells whether a profile may see a library.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="libraryId">The library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the library exists and the profile may see it.</returns>
    Task<bool> CanSeeLibraryAsync(Guid profileId, Guid libraryId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells whether every account may see a library, so that a request without a profile may be served its pictures (CAPI-10).
    /// </summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// <c>true</c> when the library exists, is not a private (home-video) library and no account is limited to chosen libraries
    /// without it; <c>false</c> otherwise, also for a library that does not exist.
    /// </returns>
    Task<bool> CanEveryAccountSeeLibraryAsync(Guid libraryId, CancellationToken cancellationToken = default);
}
