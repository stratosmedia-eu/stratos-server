// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Accounts;

/// <summary>The errors of profiles. Codes start with <c>profile.</c>.</summary>
public static class ProfileErrors
{
    /// <summary>Gets the error for a language that is not a short language tag such as <c>hr</c> or <c>en-GB</c>.</summary>
    public static Error LanguageInvalid { get; } = Error.Validation(
        "profile.languageInvalid",
        "A language is a short tag such as 'hr', 'en' or 'en-GB'.");

    /// <summary>Gets the error for a profile name that is empty, too long, or contains control characters.</summary>
    public static Error NameInvalid { get; } = Error.Validation(
        "profile.nameInvalid",
        $"A profile name has 1 to {Profile.MaxNameLength} characters and no control characters.");

    /// <summary>Gets the error for a profile name that another profile of the same account already has.</summary>
    public static Error NameTaken { get; } = Error.Conflict(
        "profile.nameTaken",
        "Another profile of this account already has this name.");

    /// <summary>Gets the error for a kids profile that would also be an account admin.</summary>
    public static Error KidCannotBeAdmin { get; } = Error.Validation(
        "profile.kidCannotBeAdmin",
        "A kids profile cannot be an account admin.");

    /// <summary>Gets the error for an avatar that is not in the built-in set.</summary>
    public static Error AvatarInvalid { get; } = Error.Validation(
        "profile.avatarInvalid",
        "The avatar is not one of the built-in avatars.");

    /// <summary>Gets the error for a caller who may change only their own profile's avatar, or any if they are an account admin.</summary>
    public static Error AvatarNotAllowed { get; } = Error.Forbidden(
        "profile.avatarNotAllowed",
        "Only the profile itself or an account admin of its account can change a profile's avatar.");

    /// <summary>Creates the error for a profile that does not exist.</summary>
    /// <param name="profileId">The identifier that was asked for.</param>
    /// <returns>A <see cref="ErrorKind.NotFound"/> error.</returns>
    public static Error NotFound(Guid profileId) => Error.NotFound(
        "profile.notFound",
        $"No profile exists with ID '{profileId}'.");
}
