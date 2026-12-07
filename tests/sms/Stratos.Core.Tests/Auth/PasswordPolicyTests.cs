// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth;

namespace Stratos.Core.Tests.Auth;

/// <summary>Tests for the password policy (AUTH-02.5, DECISIONS.md D-16).</summary>
public sealed class PasswordPolicyTests
{
    private static readonly PasswordPolicy _policy = new(["Common-Password-1!"]);

    /// <summary>Verifies that a password with every kind of character and enough length is accepted.</summary>
    /// <param name="password">The password.</param>
    [Theory]
    [InlineData("NewYork#911-Japan")]
    [InlineData("Tiger#Piano#Cloud#Maple#482")]
    [InlineData("Aa1!Aa1!Aa1!Aa")]
    [InlineData("Čuvaj šumu 2026 Ž")]
    [InlineData("correct Horse battery 7 staple")]
    public void Validate_StrongPassword_Succeeds(string password) =>
        _policy.Validate(password).IsSuccess.Should().BeTrue();

    /// <summary>Verifies the length bounds: 13 is too short, 14 passes, 128 passes, 129 is too long.</summary>
    [Fact]
    public void Validate_LengthBounds_AreExact()
    {
        // Arrange
        var thirteen = "Aa1!" + new string('a', 9);
        var fourteen = "Aa1!" + new string('a', 10);
        var max = "Aa1!" + new string('a', PasswordPolicy.MaxLength - 4);
        var tooLong = max + "a";

        // Act and Assert
        _policy.Validate(thirteen).Error.Should().Be(PasswordErrors.TooShort);
        _policy.Validate(fourteen).IsSuccess.Should().BeTrue();
        _policy.Validate(max).IsSuccess.Should().BeTrue();
        _policy.Validate(tooLong).Error.Should().Be(PasswordErrors.TooLong);
    }

    /// <summary>Verifies that a null or empty password is "too short", not a crash.</summary>
    /// <param name="password">The value.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Validate_NullOrEmpty_IsTooShort(string? password) =>
        _policy.Validate(password).Error.Should().Be(PasswordErrors.TooShort);

    /// <summary>Verifies that each missing kind of character is refused.</summary>
    /// <param name="password">A password of enough length that lacks one kind.</param>
    [Theory]
    [InlineData("abcdefghijklmn1!")]
    [InlineData("ABCDEFGHIJKLMN1!")]
    [InlineData("Abcdefghijklmn!!")]
    [InlineData("Abcdefghijklmn12")]
    [InlineData("12345678901234567890")]
    public void Validate_MissingKind_IsRefused(string password) =>
        _policy.Validate(password).Error.Should().Be(PasswordErrors.MissingCharacterKind);

    /// <summary>Verifies that a space counts as the special character (passphrases with spaces are welcome).</summary>
    [Fact]
    public void Validate_SpaceAsOnlySpecial_Succeeds() =>
        _policy.Validate("Correct horse battery 7").IsSuccess.Should().BeTrue();

    /// <summary>Verifies that a common password is refused whatever its case, and a longer variant is not.</summary>
    [Fact]
    public void Validate_CommonPassword_IsRefusedIgnoringCase()
    {
        _policy.Validate("Common-Password-1!").Error.Should().Be(PasswordErrors.TooCommon);
        _policy.Validate("COMMON-password-1!").Error.Should().Be(PasswordErrors.TooCommon);
        _policy.Validate("Common-Password-1!x").IsSuccess.Should().BeTrue();
    }

    /// <summary>Verifies that the list that ships with Stratos is embedded whole: 3,000 entries, none shorter than 8 characters.</summary>
    [Fact]
    public void Default_ShippedList_IsEmbeddedWhole()
    {
        // Arrange
        using var stream = typeof(PasswordPolicy).Assembly.GetManifestResourceStream("Stratos.Core.Auth.common-passwords.txt");
        using var reader = new StreamReader(stream!);

        // Act
        var lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);

        // Assert
        lines.Should().HaveCount(3000);
        lines.Should().OnlyContain(line => line.Trim().Length >= 8);
        PasswordPolicy.Default.Validate("NewYork#911-Japan").IsSuccess.Should().BeTrue();
    }

    /// <summary>Verifies that the messages never contain the password.</summary>
    [Fact]
    public void Errors_WeakPassword_NeverEchoThePassword()
    {
        const string password = "Aa1!tooShort";
        _policy.Validate(password).Error.Message.Should().NotContain(password);
    }

    /// <summary>
    /// Verifies the test server's relaxed policy: any password from four characters is accepted, the kinds of characters
    /// and the common list no longer matter, and the length limits still hold.
    /// </summary>
    [Fact]
    public void RelaxedForTesting_ShortSimplePassword_ChecksTheLengthOnly()
    {
        // Arrange
        var policy = PasswordPolicy.RelaxedForTesting;

        // Assert
        policy.Validate("ab12").IsSuccess.Should().BeTrue();
        policy.Validate("password").IsSuccess.Should().BeTrue();
        policy.Validate("ab1").Error.Should().Be(PasswordErrors.TooShort);
        policy.Validate(new string('a', PasswordPolicy.MaxLength + 1)).Error.Should().Be(PasswordErrors.TooLong);
        PasswordPolicy.Default.Validate("ab12").IsFailure.Should().BeTrue();
    }
}
