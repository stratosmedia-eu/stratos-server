// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth;
using Stratos.Core.Ids;
using Stratos.Core.Results;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Accounts.Commands;

/// <summary>Creates an account (household) with its first profile, for a server admin.</summary>
/// <param name="accounts">Stores the account.</param>
/// <param name="policy">The rules for a new password.</param>
/// <param name="hasher">Hashes the password.</param>
/// <param name="ids">Creates the identifiers.</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// The new account never manages the server. A household account starts without a stream limit, any other with
/// <see cref="Account.DefaultMaxConcurrentStreams"/>, unless the request names a limit (DECISIONS.md D-16). A household
/// account sees every library; a guest account sees none until the server admin chooses its libraries.
/// </remarks>
public sealed class CreateAccountHandler(IAccountRepository accounts, PasswordPolicy policy, IPasswordHasher hasher, IIdGenerator ids, TimeProvider time)
{
    /// <summary>Creates the account.</summary>
    /// <param name="request">The account's sign-in, its first profile, and its limits.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The identifier of the new account, or a <see cref="PasswordErrors"/> error, <see cref="ProfileErrors.NameInvalid"/>,
    /// <see cref="ProfileErrors.LanguageInvalid"/>, <see cref="AccountErrors.EmailInvalid"/>,
    /// <see cref="AccountErrors.MaxConcurrentStreamsInvalid"/>, <see cref="AccountErrors.RatingCountryInvalid"/>, or
    /// <see cref="AccountErrors.EmailTaken"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<Guid>> HandleAsync(CreateAccountRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var password = policy.Validate(request.Password);
        if (password.IsFailure)
        {
            return password.Error;
        }

        var now = time.GetUtcNow();
        var profile = Profile.Create(ids.NewId(), ids.NewId(), request.ProfileName, now, isAccountAdmin: true, language: request.Language);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var streams = request.MaxConcurrentStreams
            ?? (request.IsHousehold ? Account.UnlimitedStreams : Account.DefaultMaxConcurrentStreams);
        var account = Account.Create(
            ids.NewId(),
            request.Email,
            hasher.Hash(request.Password),
            isServerAdmin: false,
            streams,
            request.RatingCountry,
            [profile.Value],
            now,
            isHousehold: request.IsHousehold,
            hasAllLibraries: request.IsHousehold);
        if (account.IsFailure)
        {
            return account.Error;
        }

        var stored = await accounts.AddAsync(account.Value, cancellationToken).ConfigureAwait(false);
        return stored.IsFailure ? stored.Error : account.Value.Id;
    }
}
