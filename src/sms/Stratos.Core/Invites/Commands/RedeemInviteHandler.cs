// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Auth;
using Stratos.Core.Ids;
using Stratos.Core.Results;
using Stratos.Sdk.Invites;

namespace Stratos.Core.Invites.Commands;

/// <summary>
/// Redeems an invite (PROF-01): the invited person gets an account of their own, whose first profile is its account
/// admin, with the libraries, stream limit and remote sign-in the server admin chose. The code works once.
/// </summary>
/// <param name="invites">Finds the invite and stores the account with it.</param>
/// <param name="policy">The rules for a new password.</param>
/// <param name="hasher">Hashes the password.</param>
/// <param name="ids">Creates the identifiers.</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// The code is checked first, so that nobody without a working code can learn which e-mail addresses have an account.
/// Every reason a code does not work gives the same <see cref="InviteErrors.Invalid"/>. A failure after the code check
/// (a weak password, an e-mail address in use) leaves the invite unused, so the person can try again.
/// </remarks>
public sealed class RedeemInviteHandler(IInviteStore invites, PasswordPolicy policy, IPasswordHasher hasher, IIdGenerator ids, TimeProvider time)
{
    /// <summary>Redeems the invite.</summary>
    /// <param name="request">The code and the new account's sign-in and first profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The new account and profile, or <see cref="InviteErrors.Invalid"/>, a <see cref="PasswordErrors"/> error,
    /// <see cref="ProfileErrors.NameInvalid"/>, <see cref="ProfileErrors.LanguageInvalid"/>, <see cref="AccountErrors.EmailInvalid"/>,
    /// or <see cref="AccountErrors.EmailTaken"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<InviteRedeemedDto>> HandleAsync(RedeemInviteRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = time.GetUtcNow();
        if (InviteCode.Hash(request.Code) is not { } hash
            || await invites.FindByCodeHashAsync(hash, cancellationToken).ConfigureAwait(false) is not { } invite
            || invite.StatusAt(now) != InviteStatus.Pending)
        {
            return InviteErrors.Invalid;
        }

        var password = policy.Validate(request.Password);
        if (password.IsFailure)
        {
            return password.Error;
        }

        var profile = Profile.Create(ids.NewId(), ids.NewId(), request.ProfileName, now, isAccountAdmin: true, language: request.Language);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var account = Account.Create(
            ids.NewId(),
            request.Email,
            hasher.Hash(request.Password),
            isServerAdmin: false,
            invite.MaxConcurrentStreams,
            ratingCountry: null,
            [profile.Value],
            now,
            isHousehold: invite.IsHousehold,
            hasAllLibraries: invite.HasAllLibraries,
            allowsRemoteSignIn: invite.AllowsRemoteSignIn);
        if (account.IsFailure)
        {
            return account.Error;
        }

        var stored = await invites.RedeemAsync(invite.Id, account.Value, now, cancellationToken).ConfigureAwait(false);
        return stored.IsFailure ? stored.Error : new InviteRedeemedDto(account.Value.Id, profile.Value.Id);
    }
}
