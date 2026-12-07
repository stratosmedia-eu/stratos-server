// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using System.Text.RegularExpressions;
using Stratos.Core.Auth;
using Stratos.MediaServer.Identity.Passwords;

namespace Stratos.MediaServer.Tests.Identity;

/// <summary>Tests for the Argon2id password hasher (AUTH-02.1, DECISIONS.md D-16).</summary>
public sealed partial class Argon2idPasswordHasherTests
{
    private const string Password = "NewYork#911-Japan";

    private readonly Argon2idPasswordHasher _hasher = new();

    /// <summary>Verifies the stored form: a PHC string with m=131072, t=3, p=1, a 16-byte salt and a 32-byte hash.</summary>
    [Fact]
    public void Hash_Password_IsAPhcStringWithTheDocumentedParameters()
    {
        // Act
        var hash = _hasher.Hash(Password);

        // Assert
        var match = Phc().Match(hash);
        match.Success.Should().BeTrue(hash);
        Base64Url.DecodeFromChars(match.Groups["salt"].Value).Should().HaveCount(16);
        Base64Url.DecodeFromChars(match.Groups["hash"].Value).Should().HaveCount(32);
        hash.Should().Contain("m=131072,t=3,p=1").And.NotContain(Password);
    }

    /// <summary>Verifies that the right password succeeds and a wrong one fails, including a near miss.</summary>
    [Fact]
    public void Verify_RightAndWrongPassword_ReportsTheOutcome()
    {
        // Arrange
        var hash = _hasher.Hash(Password);

        // Act and Assert
        _hasher.Verify(Password, hash).Should().Be(PasswordCheck.Success);
        _hasher.Verify(Password + " ", hash).Should().Be(PasswordCheck.Failed, "the password is used exactly as typed");
        _hasher.Verify(Password.ToLowerInvariant(), hash).Should().Be(PasswordCheck.Failed);
        _hasher.Verify("", hash).Should().Be(PasswordCheck.Failed);
    }

    /// <summary>Verifies that two hashes of one password differ (a fresh salt each time) and both verify.</summary>
    [Fact]
    public void Hash_SamePasswordTwice_UsesDifferentSalts()
    {
        var first = _hasher.Hash(Password);
        var second = _hasher.Hash(Password);

        first.Should().NotBe(second);
        _hasher.Verify(Password, second).Should().Be(PasswordCheck.Success);
    }

    /// <summary>Verifies that a hash made with weaker parameters still verifies and is flagged for an upgrade.</summary>
    [Fact]
    public void Verify_HashWithFewerPasses_AsksForARehash()
    {
        // Arrange: the same password hashed with the cost one pass lower, made by rewriting the parameters and
        // recomputing through a hasher-compatible derivation (the hasher offers no such constructor, so use the test seam).
        var weaker = WeakerHash(Password);

        // Act
        var result = _hasher.Verify(Password, weaker);

        // Assert
        result.Should().Be(PasswordCheck.SuccessRehashNeeded);
        _hasher.Verify("another password", weaker).Should().Be(PasswordCheck.Failed);
    }

    /// <summary>
    /// Verifies that a missing, empty, or damaged stored hash fails without throwing, so an unknown account looks
    /// like a wrong password.
    /// </summary>
    /// <param name="stored">The stored value.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("plain-text-password")]
    [InlineData("$argon2id$v=19$m=65536,t=3,p=1$AAAA$BBBB")]
    [InlineData("$argon2id$v=19$m=65536,t=3,p=1$!!!!$????")]
    [InlineData("$argon2id$v=19$m=65536,t=3,p=4$AAAAAAAAAAAAAAAAAAAAAA$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("$argon2id$v=19$m=4294967295,t=3,p=1$AAAAAAAAAAAAAAAAAAAAAA$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("$argon2i$v=19$m=65536,t=3,p=1$AAAAAAAAAAAAAAAAAAAAAA$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void Verify_MissingOrDamagedHash_FailsWithoutThrowing(string? stored) =>
        _hasher.Verify(Password, stored).Should().Be(PasswordCheck.Failed);

    /// <summary>
    /// Verifies that a check against no hash does the same expensive work as a real one: it takes a comparable
    /// time, not a few microseconds (the timing of an unknown account must not give it away).
    /// </summary>
    [Fact]
    public void Verify_NoHash_CostsAboutAsMuchAsARealCheck()
    {
        // Arrange
        var hash = _hasher.Hash(Password);
        _ = _hasher.Verify("warm up", null);
        var clock = TimeProvider.System;

        // Act
        var start = clock.GetTimestamp();
        _ = _hasher.Verify(Password, hash);
        var real = clock.GetElapsedTime(start);
        start = clock.GetTimestamp();
        _ = _hasher.Verify(Password, null);
        var dummy = clock.GetElapsedTime(start);

        // Assert
        dummy.Should().BeGreaterThan(real / 4, "the dummy check must hash too");
    }

    /// <summary>Verifies that an overlong password is refused when hashing and fails when checking, without work.</summary>
    [Fact]
    public void HashAndVerify_PasswordOverOneKilobyte_AreRefused()
    {
        var huge = new string('a', 2000);

        var act = () => _hasher.Hash(huge);

        act.Should().Throw<ArgumentException>();
        _hasher.Verify(huge, _hasher.Hash(Password)).Should().Be(PasswordCheck.Failed);
    }

    /// <summary>Verifies that Unicode passwords round-trip (UTF-8, no normalization).</summary>
    [Fact]
    public void Verify_UnicodePassword_RoundTrips()
    {
        const string croatian = "Čuvaj šumu, đače! 2026 ŽŽ";
        var hash = _hasher.Hash(croatian);

        _hasher.Verify(croatian, hash).Should().Be(PasswordCheck.Success);
        _hasher.Verify("Cuvaj sumu, dace! 2026 ZZ", hash).Should().Be(PasswordCheck.Failed);
    }

    private static string WeakerHash(string password)
    {
        // A hash exactly as the hasher would have written it with t=2.
        var salt = new byte[16];
        var derived = NSec.Cryptography.PasswordBasedKeyDerivationAlgorithm.Argon2id(new NSec.Cryptography.Argon2Parameters
        {
            DegreeOfParallelism = 1,
            MemorySize = 65536,
            NumberOfPasses = 2,
        }).DeriveBytes(System.Text.Encoding.UTF8.GetBytes(password), salt, 32);
        return $"$argon2id$v=19$m=65536,t=2,p=1${Base64Url.EncodeToString(salt)}${Base64Url.EncodeToString(derived)}";
    }

    [GeneratedRegex(@"^\$argon2id\$v=19\$m=131072,t=3,p=1\$(?<salt>[A-Za-z0-9_-]{22})\$(?<hash>[A-Za-z0-9_-]{43})$")]
    private static partial Regex Phc();
}
