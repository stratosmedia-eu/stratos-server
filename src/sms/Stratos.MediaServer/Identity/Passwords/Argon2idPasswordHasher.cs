// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NSec.Cryptography;
using Stratos.Core.Auth;

namespace Stratos.MediaServer.Identity.Passwords;

/// <summary>
/// Argon2id with <c>m=131072 KiB, t=3, p=1</c> (DECISIONS.md D-16; memory raised from 64 MiB by the owner, 2026-10-23), stored as a PHC string
/// <c>$argon2id$v=19$m=131072,t=3,p=1$&lt;salt&gt;$&lt;hash&gt;</c>. Older hashes with less memory are re-hashed at the next sign-in.
/// </summary>
/// <remarks>
/// <c>p=1</c> because libsodium, which NSec wraps, accepts no other value. The parameters are read back from
/// the stored string at every check, so raising them later needs no migration: <see cref="PasswordCheck.SuccessRehashNeeded"/>
/// tells the caller to store a new hash at the next successful sign-in. Parameters read from a stored string are
/// bounded before they are used, so a damaged row cannot ask for gigabytes of memory.
/// </remarks>
internal sealed class Argon2idPasswordHasher : IPasswordHasher
{
    /// <summary>The memory cost in KiB.</summary>
    public const int MemoryKib = 131072;

    /// <summary>The number of passes.</summary>
    public const int Passes = 3;

    private const int Parallelism = 1;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    private const int MaxMemoryKib = 1024 * 1024;
    private const int MaxPasses = 20;
    private const int MaxPasswordBytes = 1024;
    private const string Prefix = "$argon2id$v=19$";

    private readonly Lazy<string> _dummyHash;

    /// <summary>Initializes the hasher.</summary>
    public Argon2idPasswordHasher() => _dummyHash = new Lazy<string>(() => Hash("a password that matches nobody"));

    /// <inheritdoc/>
    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        var bytes = Encoding.UTF8.GetBytes(password);
        if (bytes.Length > MaxPasswordBytes)
        {
            throw new ArgumentException("The password is too long to hash.", nameof(password));
        }

        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Derive(bytes, salt, MemoryKib, Passes);
        CryptographicOperations.ZeroMemory(bytes);
        return $"{Prefix}m={MemoryKib.ToString(CultureInfo.InvariantCulture)},t={Passes.ToString(CultureInfo.InvariantCulture)},p={Parallelism.ToString(CultureInfo.InvariantCulture)}${Base64Url.EncodeToString(salt)}${Base64Url.EncodeToString(hash)}";
    }

    /// <inheritdoc/>
    public PasswordCheck Verify(string password, string? storedHash)
    {
        ArgumentNullException.ThrowIfNull(password);

        var bytes = Encoding.UTF8.GetBytes(password);
        try
        {
            if (bytes.Length > MaxPasswordBytes)
            {
                return PasswordCheck.Failed;
            }

            if (storedHash is null || !TryParse(storedHash, out var parameters))
            {
                // Same work as a real check, so a missing account or a damaged row is not faster.
                _ = TryParse(_dummyHash.Value, out var dummy);
                _ = Derive(bytes, dummy.Salt, dummy.MemoryKib, dummy.Passes);
                return PasswordCheck.Failed;
            }

            var actual = Derive(bytes, parameters.Salt, parameters.MemoryKib, parameters.Passes);
            if (!CryptographicOperations.FixedTimeEquals(actual, parameters.Hash))
            {
                return PasswordCheck.Failed;
            }

            return parameters.MemoryKib < MemoryKib || parameters.Passes < Passes
                ? PasswordCheck.SuccessRehashNeeded
                : PasswordCheck.Success;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static byte[] Derive(byte[] password, byte[] salt, int memoryKib, int passes)
    {
        var algorithm = PasswordBasedKeyDerivationAlgorithm.Argon2id(new Argon2Parameters
        {
            DegreeOfParallelism = Parallelism,
            MemorySize = memoryKib,
            NumberOfPasses = passes,
        });
        return algorithm.DeriveBytes(password, salt, HashBytes);
    }

    private static bool TryParse(string stored, out (int MemoryKib, int Passes, byte[] Salt, byte[] Hash) parameters)
    {
        parameters = default;
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var parts = stored[Prefix.Length..].Split('$');
        if (parts.Length != 3)
        {
            return false;
        }

        var settings = parts[0].Split(',');
        if (settings.Length != 3
            || !TryReadSetting(settings[0], "m=", out var memory) || memory is < 8 or > MaxMemoryKib
            || !TryReadSetting(settings[1], "t=", out var passes) || passes is < 1 or > MaxPasses
            || !TryReadSetting(settings[2], "p=", out var parallelism) || parallelism != Parallelism)
        {
            return false;
        }

        try
        {
            if (Base64Url.DecodeFromChars(parts[1]) is not { Length: SaltBytes } salt
                || Base64Url.DecodeFromChars(parts[2]) is not { Length: HashBytes } hash)
            {
                return false;
            }

            parameters = (memory, passes, salt, hash);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static bool TryReadSetting(string text, string name, out int value)
    {
        value = 0;
        return text.StartsWith(name, StringComparison.Ordinal)
            && int.TryParse(text.AsSpan(name.Length), NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}
