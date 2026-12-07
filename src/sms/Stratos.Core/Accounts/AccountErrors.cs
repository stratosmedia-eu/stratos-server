// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Accounts;

/// <summary>The errors of accounts (households). Codes start with <c>account.</c>.</summary>
public static class AccountErrors
{
    /// <summary>Gets the error for an e-mail address that does not look like one.</summary>
    public static Error EmailInvalid { get; } = Error.Validation(
        "account.emailInvalid",
        $"An e-mail address has the form name@domain, at most {Account.MaxEmailLength} characters.");

    /// <summary>Gets the error for an e-mail address that another account already uses.</summary>
    public static Error EmailTaken { get; } = Error.Conflict(
        "account.emailTaken",
        "Another account already uses this e-mail address.");

    /// <summary>Gets the error for a stream limit outside the allowed range.</summary>
    public static Error MaxConcurrentStreamsInvalid { get; } = Error.Validation(
        "account.maxConcurrentStreamsInvalid",
        $"The number of concurrent streams is between {Account.UnlimitedStreams} (no limit) and {Account.MaxConcurrentStreamsLimit}.");

    /// <summary>Gets the error for a rating country that is not a two-letter code.</summary>
    public static Error RatingCountryInvalid { get; } = Error.Validation(
        "account.ratingCountryInvalid",
        "A rating country is a two-letter ISO 3166-1 code.");

    /// <summary>Gets the error for an account that would be left without a profile that can manage it.</summary>
    public static Error AdminProfileRequired { get; } = Error.Validation(
        "account.adminProfileRequired",
        "An account needs at least one profile that is an account admin.");

    /// <summary>Gets the error for deleting the only account that manages the server.</summary>
    public static Error LastServerAdmin { get; } = Error.Conflict(
        "account.lastServerAdmin",
        "This is the only account that manages the server. Make another account a server admin first.");

    /// <summary>The owner's account cannot be deleted; the role moves only by an ownership transfer (SSM-08.3).</summary>
    public static Error OwnerLocked { get; } = Error.Conflict(
        "account.ownerLocked",
        "This is the owner of the server. Transfer the ownership to another server admin first.");

    /// <summary>Someone other than the owner asked for an ownership transfer.</summary>
    public static Error NotOwner { get; } = Error.Forbidden(
        "account.notOwner",
        "Only the owner of the server can transfer the ownership.");

    /// <summary>
    /// The password that confirms an ownership transfer is wrong. Not a 401, so that a client does not take it for an ended
    /// sign-in.
    /// </summary>
    public static Error OwnerPasswordWrong { get; } = Error.Unprocessable(
        "account.ownerPasswordWrong",
        "That is not the owner's password.");

    /// <summary>The server has an owner already (recovery refuses), or the account is no server admin.</summary>
    public static Error OwnerNotSettable { get; } = Error.Conflict(
        "account.ownerNotSettable",
        "The server has an owner already, or this account does not manage the server.");

    /// <summary>The account that should become the owner is the owner already, or no server admin.</summary>
    public static Error TransferTargetInvalid { get; } = Error.Validation(
        "account.transferTargetInvalid",
        "The ownership goes to another account that manages the server.");

    /// <summary>Gets the error for an account that already has as many profiles as it may have.</summary>
    public static Error ProfileLimitReached { get; } = Error.Conflict(
        "account.profileLimitReached",
        "The account already has the largest number of profiles the server allows.");

    /// <summary>Gets the error for a profile limit outside the range a server admin can set.</summary>
    public static Error ProfileLimitInvalid { get; } = Error.Validation(
        "account.profileLimitInvalid",
        $"The profile limit is a whole number from 1 to {Account.MaxProfilesCeiling}.");

    /// <summary>Creates the error for an account that does not exist.</summary>
    /// <param name="accountId">The identifier that was asked for.</param>
    /// <returns>A <see cref="ErrorKind.NotFound"/> error.</returns>
    public static Error NotFound(Guid accountId) => Error.NotFound(
        "account.notFound",
        $"No account exists with ID '{accountId}'.");
}
