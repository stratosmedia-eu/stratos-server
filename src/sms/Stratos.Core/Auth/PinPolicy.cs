// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Auth;

/// <summary>The form of a profile PIN: 4 to 8 digits. A PIN is a convenience lock inside a household, not a password.</summary>
public static class PinPolicy
{
    /// <summary>The fewest digits of a PIN.</summary>
    public const int MinLength = 4;

    /// <summary>The most digits of a PIN.</summary>
    public const int MaxLength = 8;

    /// <summary>How many wrong PINs in a row lock PIN entry for a profile.</summary>
    public const int MaxFailures = 5;

    /// <summary>How long PIN entry stays locked.</summary>
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    /// <summary>Checks a new PIN.</summary>
    /// <param name="pin">The PIN as typed.</param>
    /// <returns>Success, or <see cref="PinErrors.Invalid"/>.</returns>
    public static Result Validate(string? pin) =>
        pin is { Length: >= MinLength and <= MaxLength } && pin.All(char.IsAsciiDigit) ? Result.Success() : PinErrors.Invalid;
}
