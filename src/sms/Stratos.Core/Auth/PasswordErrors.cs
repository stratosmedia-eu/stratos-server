// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Auth;

/// <summary>The reasons <see cref="PasswordPolicy"/> refuses a password. Codes start with <c>password.</c>.</summary>
/// <remarks>The messages say what to change; they never repeat the password.</remarks>
public static class PasswordErrors
{
    /// <summary>Gets the error for a password shorter than <see cref="PasswordPolicy.MinLength"/>.</summary>
    public static Error TooShort { get; } = Error.Validation(
        "password.tooShort",
        $"A password has at least {PasswordPolicy.MinLength} characters.");

    /// <summary>Gets the error for a password longer than <see cref="PasswordPolicy.MaxLength"/>.</summary>
    public static Error TooLong { get; } = Error.Validation(
        "password.tooLong",
        $"A password has at most {PasswordPolicy.MaxLength} characters.");

    /// <summary>Gets the error for a password that lacks a lower-case letter, an upper-case letter, a digit, or a special character.</summary>
    public static Error MissingCharacterKind { get; } = Error.Validation(
        "password.missingCharacterKind",
        "A password has at least one lower-case letter, one upper-case letter, one digit, and one special character.");

    /// <summary>Gets the error for a password that is on the list of the most common passwords.</summary>
    public static Error TooCommon { get; } = Error.Validation(
        "password.tooCommon",
        "This password is one of the most common ones. Choose another, or use the suggested passphrase.");
}
