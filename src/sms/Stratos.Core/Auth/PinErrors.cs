// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Auth;

/// <summary>The errors of profile PINs. Codes start with <c>pin.</c>.</summary>
public static class PinErrors
{
    /// <summary>Gets the error for a new PIN that is not 4 to 8 digits.</summary>
    public static Error Invalid { get; } = Error.Validation(
        "pin.invalid",
        $"A PIN has {PinPolicy.MinLength} to {PinPolicy.MaxLength} digits.");

    /// <summary>Gets the error for a wrong PIN.</summary>
    public static Error Incorrect { get; } = Error.Unauthorized(
        "pin.incorrect",
        "The PIN is incorrect.");

    /// <summary>Gets the error for a profile whose PIN entry is locked after too many wrong PINs.</summary>
    public static Error Locked { get; } = Error.Forbidden(
        "pin.locked",
        $"Too many wrong PINs. Try again in {(int)PinPolicy.LockDuration.TotalMinutes} minutes, or ask an account admin to unlock the profile with the account's password.");

    /// <summary>Gets the error for opening a profile that has no PIN while its account has a kids profile (PROF-12): the profile sets one first.</summary>
    public static Error Required { get; } = Error.Conflict(
        "pin.required",
        "This profile needs a PIN, because the account has a kids profile. Set one first.");

    /// <summary>Gets the error for giving the account its first kids profile (or a new account-admin profile while it has one) when an account-admin profile has no PIN (PROF-12): the admin profiles set theirs first.</summary>
    public static Error AdminPinRequired { get; } = Error.Conflict(
        "pin.adminPinRequired",
        "Every account-admin profile needs a PIN once the account has a kids profile. Set the PINs of the admin profiles first.");

    /// <summary>Gets the error for removing a PIN while the account has a kids profile (PROF-12).</summary>
    public static Error RemovalNotAllowed { get; } = Error.Conflict(
        "pin.removalNotAllowed",
        "A PIN cannot be removed while the account has a kids profile.");

    /// <summary>Gets the error for the first-PIN step on another profile than the signed-in one, by a caller who is not an account admin.</summary>
    public static Error FirstNotAllowed { get; } = Error.Forbidden(
        "pin.firstNotAllowed",
        "Only the profile itself, or an account admin, can set its first PIN.");

    /// <summary>Gets the error for the first-PIN step on a profile that already has a PIN, or in an account without a kids profile.</summary>
    public static Error AlreadySet { get; } = Error.Conflict(
        "pin.alreadySet",
        "This profile does not need a first PIN.");
}
