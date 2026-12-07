// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Stratos.Core.Auth;

namespace Stratos.MediaServer.Identity.Passwords;

/// <summary>
/// Hashes profile PINs with HMAC-SHA-256 under the profile's own random PIN key, which is stored wrapped with this
/// server's data protection (DECISIONS.md D-16).
/// </summary>
/// <param name="dataProtection">Wraps and unwraps the PIN keys.</param>
/// <remarks>
/// <para>
/// A PIN has at most a hundred million values, so no slow hash can protect it against someone who has the hash
/// <b>and</b> the key. What protects it is that the key is never in the database in plain form: the database holds
/// it wrapped with the key ring in the data directory. A leaked database or a backup of it gives no way to test a
/// guess. Online guessing is limited by <see cref="PinAttempts"/>.
/// </para>
/// <para>
/// The key belongs to the profile (32 random bytes, made with its first PIN), so a PIN is set once for every server of
/// a household: when a household is copied, the app carries each profile's key and hash, and the new server wraps the
/// key with its own protection. A profile moved to another account keeps key and PIN (D-14).
/// </para>
/// <para>Format: <c>pin2$&lt;salt, base64&gt;$&lt;mac, base64&gt;</c>.</para>
/// </remarks>
internal sealed class KeyedPinHasher(IDataProtectionProvider dataProtection) : IPinHasher
{
    private const string Prefix = "pin2";
    private const string Purpose = "Stratos.ProfilePinKey.v1";
    private const int SaltLength = 16;
    private const int KeyLength = 32;

    private readonly IDataProtector _protector = dataProtection.CreateProtector(Purpose);

    /// <inheritdoc/>
    public PinHashResult Hash(string pin, string? pinKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(pin);

        // A key this server cannot unwrap (another server's, a lost key ring) is replaced: the profile has one PIN,
        // and the new hash is the only one that has to verify.
        var key = pinKey is null ? null : Unwrap(pinKey);
        var wrapped = pinKey;
        if (key is null)
        {
            key = RandomNumberGenerator.GetBytes(KeyLength);
            wrapped = Convert.ToBase64String(_protector.Protect(key));
        }

        try
        {
            var salt = RandomNumberGenerator.GetBytes(SaltLength);
            return new PinHashResult(wrapped!, $"{Prefix}${Convert.ToBase64String(salt)}${Convert.ToBase64String(Compute(key, salt, pin))}");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <inheritdoc/>
    public bool Verify(string pin, string pinHash, string pinKey)
    {
        ArgumentNullException.ThrowIfNull(pin);
        ArgumentNullException.ThrowIfNull(pinHash);
        ArgumentNullException.ThrowIfNull(pinKey);

        var parts = pinHash.Split('$');
        if (parts.Length != 3 || parts[0] != Prefix)
        {
            return false;
        }

        var salt = new byte[SaltLength];
        Span<byte> mac = stackalloc byte[HMACSHA256.HashSizeInBytes];
        if (!Convert.TryFromBase64String(parts[1], salt, out var saltLength) || saltLength != SaltLength
            || !Convert.TryFromBase64String(parts[2], mac, out var macLength) || macLength != mac.Length
            || Unwrap(pinKey) is not { } key)
        {
            return false;
        }

        try
        {
            return CryptographicOperations.FixedTimeEquals(Compute(key, salt, pin), mac);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static byte[] Compute(byte[] key, byte[] salt, string pin)
    {
        byte[] message = [.. salt, .. Encoding.UTF8.GetBytes(pin)];
        return HMACSHA256.HashData(key, message);
    }

    private byte[]? Unwrap(string pinKey)
    {
        try
        {
            var key = _protector.Unprotect(Convert.FromBase64String(pinKey));
            return key.Length == KeyLength ? key : null;
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return null;
        }
    }
}
