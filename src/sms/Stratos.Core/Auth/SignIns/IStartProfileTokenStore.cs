// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth.SignIns;

/// <summary>Stores the start tokens of device sign-ins (GAPS #126): at most one per sign-in.</summary>
public interface IStartProfileTokenStore
{
    /// <summary>Stores the start token of a sign-in, replacing its earlier one, only while the sign-in is active.</summary>
    /// <param name="token">The token's hash, sign-in and profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when it was stored; <c>false</c> when the sign-in does not exist or has ended.</returns>
    Task<bool> SetAsync(StartProfileToken token, CancellationToken cancellationToken = default);

    /// <summary>Finds the start token of a sign-in.</summary>
    /// <param name="signInId">The sign-in.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The token, or <c>null</c> when the sign-in has none or has ended.</returns>
    Task<StartProfileToken?> FindAsync(Guid signInId, CancellationToken cancellationToken = default);

    /// <summary>Removes the start token of a sign-in.</summary>
    /// <param name="signInId">The sign-in.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when it is gone.</returns>
    Task DeleteAsync(Guid signInId, CancellationToken cancellationToken = default);

    /// <summary>Removes every start token of a profile, on all sign-ins (its PIN or right changed, or it was deleted).</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when they are gone.</returns>
    Task DeleteForProfileAsync(Guid profileId, CancellationToken cancellationToken = default);
}
