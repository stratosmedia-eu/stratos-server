// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Stratos.Core.Auth.SecondFactors;

/// <summary>
/// Time-based one-time passwords (RFC 6238 over RFC 4226; 2FA-01, D-34): HMAC-SHA1, 6 digits, 30-second steps, the
/// defaults every authenticator app supports.
/// </summary>
public static class Totp
{
    /// <summary>The number of digits of a code.</summary>
    public const int Digits = 6;

    /// <summary>The length of a step in seconds.</summary>
    public const int StepSeconds = 30;

    /// <summary>The length of a secret in bytes (160 bits, RFC 4226 §4 asks for at least 128).</summary>
    public const int SecretLength = 20;

    /// <summary>How many steps before and after the current one are accepted (±30 s for clock drift).</summary>
    public const int Window = 1;

    /// <summary>Creates a new random secret.</summary>
    /// <returns><see cref="SecretLength"/> random bytes.</returns>
    public static byte[] NewSecret() => RandomNumberGenerator.GetBytes(SecretLength);

    /// <summary>Gets the step a time falls in (seconds since the Unix epoch divided by <see cref="StepSeconds"/>).</summary>
    /// <param name="time">The time.</param>
    /// <returns>The step.</returns>
    public static long StepAt(DateTimeOffset time) => time.ToUnixTimeSeconds() / StepSeconds;

    /// <summary>Computes the code of a step.</summary>
    /// <param name="secret">The shared secret.</param>
    /// <param name="step">The step.</param>
    /// <param name="digits">The number of digits (6 for every code Stratos checks; 8 only for the RFC test vectors).</param>
    /// <returns>The code, left-padded with zeros.</returns>
    [SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "RFC 6238/4226 define TOTP over HMAC-SHA1 and authenticator apps expect it; HMAC-SHA1 does not depend on SHA-1 collision resistance (2FA-R1).")]
    public static string Code(ReadOnlySpan<byte> secret, long step, int digits = Digits)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(digits, 6);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(digits, 8);
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        Span<byte> hash = stackalloc byte[HMACSHA1.HashSizeInBytes];
        HMACSHA1.HashData(secret, counter, hash);

        // Dynamic truncation (RFC 4226 §5.3).
        var offset = hash[^1] & 0x0F;
        var binary = (BinaryPrimitives.ReadInt32BigEndian(hash[offset..]) & 0x7FFF_FFFF) % (int)Math.Pow(10, digits);
        return binary.ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0');
    }

    /// <summary>
    /// Finds the step a code belongs to: the current step or one within <see cref="Window"/>, and only a step after the
    /// last one accepted, so every code works once (replay guard).
    /// </summary>
    /// <param name="secret">The shared secret.</param>
    /// <param name="code">The code the person typed.</param>
    /// <param name="now">The server's time.</param>
    /// <param name="lastUsedStep">The step of the last accepted code, or <c>null</c> when none was accepted yet.</param>
    /// <returns>The matching step, or <c>null</c> when the code is wrong, outside the window, or already used.</returns>
    public static long? Match(ReadOnlySpan<byte> secret, string code, DateTimeOffset now, long? lastUsedStep)
    {
        if (code is null || code.Length != Digits || !code.All(char.IsAsciiDigit))
        {
            return null;
        }

        var typed = Encoding.ASCII.GetBytes(code);
        long? found = null;
        var current = StepAt(now);

        // Every candidate is computed and compared in constant time, so the time taken says nothing about which one matched.
        for (var step = current - Window; step <= current + Window; step++)
        {
            var matches = CryptographicOperations.FixedTimeEquals(typed, Encoding.ASCII.GetBytes(Code(secret, step)));
            if (matches && step > (lastUsedStep ?? long.MinValue) && found is null)
            {
                found = step;
            }
        }

        return found;
    }
}
