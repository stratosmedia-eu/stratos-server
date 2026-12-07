// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth;

/// <summary>
/// Hashes profile PINs with the profile's own PIN key (DECISIONS.md D-16). The key is stored only wrapped with the
/// server's data protection, so a copy of the database alone does not let anyone try the few thousand possible PINs,
/// and because the key belongs to the profile, a PIN is set once for every server of a household.
/// </summary>
public interface IPinHasher
{
    /// <summary>Hashes a PIN with the profile's PIN key, creating the key when the profile has none it can use.</summary>
    /// <param name="pin">The PIN, already checked by <see cref="PinPolicy"/>.</param>
    /// <param name="pinKey">The profile's wrapped PIN key, or <c>null</c> before its first PIN.</param>
    /// <returns>The wrapped key to store (the same one, or a new one) and the hash.</returns>
    PinHashResult Hash(string pin, string? pinKey);

    /// <summary>Checks a PIN against a stored hash, in constant time for the comparison.</summary>
    /// <param name="pin">The PIN as typed.</param>
    /// <param name="pinHash">The stored hash.</param>
    /// <param name="pinKey">The profile's wrapped PIN key.</param>
    /// <returns><c>true</c> when the PIN is right; <c>false</c> also for a hash or key that cannot be read.</returns>
    bool Verify(string pin, string pinHash, string pinKey);
}
