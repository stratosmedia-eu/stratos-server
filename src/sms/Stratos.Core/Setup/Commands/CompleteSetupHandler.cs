// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Auth;
using Stratos.Core.Ids;
using Stratos.Core.Results;
using Stratos.Core.Server;
using Stratos.Sdk.Server;

namespace Stratos.Core.Setup.Commands;

/// <summary>
/// Finishes the first-run setup: stores the wizard's regional settings and creates the server's first account,
/// the server admin (DECISIONS.md D-16). Works once, while the server has no account.
/// </summary>
/// <param name="store">Stores the account and the settings together.</param>
/// <param name="policy">The rules for a new password.</param>
/// <param name="hasher">Hashes the password.</param>
/// <param name="ids">Creates the identifiers.</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// The caller decides who may call this (the host asks callers from another machine for the one-time setup
/// code). The server owner's account is a household account without a stream limit.
/// </remarks>
public sealed class CompleteSetupHandler(ISetupStore store, PasswordPolicy policy, IPasswordHasher hasher, IIdGenerator ids, TimeProvider time)
{
    /// <summary>Creates the admin account and stores the settings.</summary>
    /// <param name="request">The answers of the wizard. Its setup code is not looked at here.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The identifiers of the new account and profile, or <see cref="SetupErrors.AlreadyCompleted"/>, a
    /// <see cref="PasswordErrors"/> error, a <see cref="RegionalSettingsErrors"/> error,
    /// <see cref="ProfileErrors.NameInvalid"/>, <see cref="ProfileErrors.LanguageInvalid"/>, or
    /// <see cref="AccountErrors.EmailInvalid"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<SetupAdminResponse>> HandleAsync(SetupAdminRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (await store.IsCompletedAsync(cancellationToken).ConfigureAwait(false))
        {
            return SetupErrors.AlreadyCompleted;
        }

        // Everything cheap is checked before the password is hashed, which is the expensive step by design.
        var password = policy.Validate(request.Password);
        if (password.IsFailure)
        {
            return password.Error;
        }

        var regional = RegionalSettings.Create(request.TimeZone, request.TimeFormat, request.DateFormat, request.ServerLanguage);
        if (regional.IsFailure)
        {
            return regional.Error;
        }

        var now = time.GetUtcNow();
        var profile = Profile.Create(ids.NewId(), ids.NewId(), request.ProfileName, now, isAccountAdmin: true, language: request.AdminLanguage);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var account = Account.Create(
            ids.NewId(),
            request.Email,
            hasher.Hash(request.Password),
            isServerAdmin: true,
            Account.UnlimitedStreams,
            ratingCountry: null,
            [profile.Value],
            now,
            isHousehold: true,
            hasAllLibraries: true,
            isOwner: true);
        if (account.IsFailure)
        {
            return account.Error;
        }

        var stored = await store.CompleteAsync(account.Value, regional.Value.ToSettings(), now, cancellationToken).ConfigureAwait(false);
        return stored.IsFailure ? stored.Error : new SetupAdminResponse(account.Value.Id, profile.Value.Id);
    }
}
