// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;

namespace Stratos.Relay.Protocol;

/// <summary>
/// Session IDs: 16 random bytes the relay chooses for each client connection, unpadded base64url (22 characters). They
/// name the session in every signaling message; nobody but the two peers and the relay learns one.
/// </summary>
public static class RelaySessionIds
{
    /// <summary>The length of a session ID in bytes.</summary>
    public const int Bytes = 16;

    /// <summary>Creates a fresh session ID from the cryptographic random generator.</summary>
    /// <returns>The ID as text.</returns>
    public static string Create() => RelayEncoding.Encode(RandomNumberGenerator.GetBytes(Bytes));

    /// <summary>Checks the form of a received session ID: exactly 16 bytes in canonical unpadded base64url.</summary>
    /// <param name="text">The received text.</param>
    /// <returns><c>true</c> when the text is a session ID in its one spelling.</returns>
    public static bool IsValid(string? text) => RelayEncoding.TryDecodeExact(text, Bytes, out _);
}
