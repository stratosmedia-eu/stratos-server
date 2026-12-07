// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth.SecondFactors;

/// <summary>Stores accounts' second factors (2FA-01: the authenticator app; table <c>second_factors</c>).</summary>
public interface ISecondFactorStore
{
    /// <summary>Stores an account's authenticator app; an account has at most one.</summary>
    /// <param name="factor">The factor, with its encrypted secret.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when stored; <c>false</c> when the account already has one.</returns>
    Task<bool> AddTotpAsync(TotpFactor factor, CancellationToken cancellationToken = default);

    /// <summary>Finds an account's authenticator app.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The factor, or <c>null</c> when the account has none.</returns>
    Task<TotpFactor?> FindTotpAsync(Guid accountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records an accepted code's step, only when it is after the last recorded one, in one statement: of two requests
    /// with the same code, only one succeeds.
    /// </summary>
    /// <param name="factorId">The factor.</param>
    /// <param name="timeStep">The step of the accepted code.</param>
    /// <param name="usedAt">The time it was used.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the step was recorded; <c>false</c> when it (or a later one) was used already.</returns>
    Task<bool> TryUseStepAsync(Guid factorId, long timeStep, DateTimeOffset usedAt, CancellationToken cancellationToken = default);

    /// <summary>Removes an account's authenticator app.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when one was removed.</returns>
    Task<bool> RemoveTotpAsync(Guid accountId, CancellationToken cancellationToken = default);
}
