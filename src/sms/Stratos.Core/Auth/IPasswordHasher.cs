// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth;

/// <summary>Hashes passwords for storage and checks them at sign-in (security.md "Password Storage").</summary>
public interface IPasswordHasher
{
    /// <summary>Hashes a password with a fresh random salt.</summary>
    /// <param name="password">The password as typed.</param>
    /// <returns>A self-describing hash string that carries its algorithm, parameters, and salt.</returns>
    /// <exception cref="ArgumentException">Thrown when the password is empty or longer than the hasher accepts.</exception>
    string Hash(string password);

    /// <summary>Checks a password against a stored hash, in constant time for the comparison.</summary>
    /// <param name="password">The password as typed.</param>
    /// <param name="storedHash">The stored hash, or <c>null</c> when no account matched.</param>
    /// <returns>
    /// The outcome. A <c>null</c> or damaged hash still costs the same work as a real one and returns
    /// <see cref="PasswordCheck.Failed"/>, so the response time does not tell whether an account exists.
    /// </returns>
    PasswordCheck Verify(string password, string? storedHash);
}
