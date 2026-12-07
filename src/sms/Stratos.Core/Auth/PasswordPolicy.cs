// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Reflection;
using Stratos.Core.Results;

namespace Stratos.Core.Auth;

/// <summary>
/// The rules a new password must meet (DECISIONS.md D-16): 14 to 128 characters, at least one lower-case letter,
/// one upper-case letter, one digit, and one special character, and not on the list of common passwords.
/// </summary>
/// <remarks>
/// The password is judged exactly as typed: no trimming, no case folding, no Unicode normalization. Letters and
/// digits are the Unicode ones (a Croatian <c>Č</c> counts as an upper-case letter); a special character is any
/// character that is neither a letter nor a digit, a space included. Existing passwords are never re-checked
/// against the policy at sign-in, only new ones.
/// <para>
/// <see cref="RelaxedForTesting"/> drops every rule except the length (<see cref="RelaxedMinLength"/> to
/// <see cref="MaxLength"/>). It exists for test servers only, where family members test
/// with short passwords; the host switches it on with <c>Stratos:RelaxedPasswordsForTesting</c> and warns at every start.
/// </para>
/// </remarks>
public sealed class PasswordPolicy
{
    /// <summary>The fewest characters a password has.</summary>
    public const int MinLength = 14;

    /// <summary>The fewest characters a password has under <see cref="RelaxedForTesting"/>.</summary>
    public const int RelaxedMinLength = 4;

    /// <summary>The most characters a password has; it bounds the work of hashing a hostile request.</summary>
    public const int MaxLength = 128;

    private const string CommonPasswordsResource = "Stratos.Core.Auth.common-passwords.txt";

    private static readonly Lazy<PasswordPolicy> _default = new(() => new PasswordPolicy(LoadCommonPasswords()));

    private readonly HashSet<string> _common;
    private readonly bool _relaxed;

    /// <summary>Initializes a policy with its own list of common passwords (tests use a short one).</summary>
    /// <param name="commonPasswords">The passwords that are refused, compared without regard to case.</param>
    public PasswordPolicy(IEnumerable<string> commonPasswords)
    {
        ArgumentNullException.ThrowIfNull(commonPasswords);
        _common = new HashSet<string>(commonPasswords, StringComparer.OrdinalIgnoreCase);
    }

    private PasswordPolicy(bool relaxed)
        : this([])
    {
        _relaxed = relaxed;
    }

    /// <summary>Gets the policy with the list of common passwords that ships with Stratos.</summary>
    public static PasswordPolicy Default => _default.Value;

    /// <summary>Gets a policy that checks the length only; for a test server, never for a real one (see remarks).</summary>
    public static PasswordPolicy RelaxedForTesting { get; } = new(relaxed: true);

    /// <summary>Checks a new password.</summary>
    /// <param name="password">The password as typed.</param>
    /// <returns>Success, or the first rule it breaks: too short, too long, a missing kind of character, or too common.</returns>
    public Result Validate(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < (_relaxed ? RelaxedMinLength : MinLength))
        {
            return PasswordErrors.TooShort;
        }

        if (password.Length > MaxLength)
        {
            return PasswordErrors.TooLong;
        }

        if (_relaxed)
        {
            return Result.Success();
        }

        var (lower, upper, digit, special) = (false, false, false, false);
        foreach (var character in password)
        {
            lower |= char.IsLower(character);
            upper |= char.IsUpper(character);
            digit |= char.IsDigit(character);
            special |= !char.IsLetterOrDigit(character);
        }

        if (!(lower && upper && digit && special))
        {
            return PasswordErrors.MissingCharacterKind;
        }

        return _common.Contains(password) ? PasswordErrors.TooCommon : Result.Success();
    }

    private static string[] LoadCommonPasswords()
    {
        using var stream = typeof(PasswordPolicy).GetTypeInfo().Assembly.GetManifestResourceStream(CommonPasswordsResource)
            ?? throw new InvalidOperationException($"The embedded resource {CommonPasswordsResource} is missing.");
        using var reader = new StreamReader(stream);
        var words = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0)
            {
                words.Add(line);
            }
        }

        return [.. words];
    }
}
