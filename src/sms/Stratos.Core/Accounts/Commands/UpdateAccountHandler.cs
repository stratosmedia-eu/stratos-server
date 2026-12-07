// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Accounts.Commands;

/// <summary>Changes what a server admin sets for an account: household or guest, the stream limit, the rating country.</summary>
/// <param name="accounts">Loads and stores the account.</param>
/// <param name="time">The clock.</param>
/// <remarks>A lower stream limit stops nothing that is playing; it counts when the next stream starts (DECISIONS.md D-16).</remarks>
public sealed class UpdateAccountHandler(IAccountRepository accounts, TimeProvider time)
{
    /// <summary>Replaces the account's limits.</summary>
    /// <param name="accountId">The identifier of the account.</param>
    /// <param name="request">The new values.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success, or <see cref="AccountErrors.NotFound"/>, <see cref="AccountErrors.MaxConcurrentStreamsInvalid"/>, or
    /// <see cref="AccountErrors.RatingCountryInvalid"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid accountId, UpdateAccountRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var account = await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return AccountErrors.NotFound(accountId);
        }

        var now = time.GetUtcNow();
        var changed = account.WithLimits(request.MaxConcurrentStreams, request.IsHousehold, request.RatingCountry, now);
        return changed.IsFailure
            ? changed.Error
            : await accounts.UpdateAsync(changed.Value.WithRemoteSignIn(request.AllowsRemoteSignIn, now), cancellationToken).ConfigureAwait(false);
    }
}
