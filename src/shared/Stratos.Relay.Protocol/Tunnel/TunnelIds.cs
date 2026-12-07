// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>Tunnel IDs and join secrets: random bytes from the cryptographic generator, unpadded base64url.</summary>
public static class TunnelIds
{
    /// <summary>Creates a fresh tunnel ID (<see cref="TunnelProtocol.TunnelIdBytes"/> bytes, 22 characters).</summary>
    /// <returns>The ID as text.</returns>
    public static string Create() => RelayEncoding.Encode(RandomNumberGenerator.GetBytes(TunnelProtocol.TunnelIdBytes));

    /// <summary>Creates a fresh join secret (<see cref="TunnelProtocol.JoinSecretBytes"/> bytes, 43 characters).</summary>
    /// <returns>The secret as text.</returns>
    public static string CreateJoinSecret() => RelayEncoding.Encode(RandomNumberGenerator.GetBytes(TunnelProtocol.JoinSecretBytes));

    /// <summary>Checks the form of a received tunnel ID: exactly 16 bytes in canonical unpadded base64url.</summary>
    /// <param name="text">The received text.</param>
    /// <returns><c>true</c> when the text is a tunnel ID in its one spelling.</returns>
    public static bool IsValid(string? text) => RelayEncoding.TryDecodeExact(text, TunnelProtocol.TunnelIdBytes, out _);

    /// <summary>Checks the form of a received join secret: exactly 32 bytes in canonical unpadded base64url.</summary>
    /// <param name="text">The received text.</param>
    /// <returns><c>true</c> when the text is a join secret in its one spelling.</returns>
    public static bool IsValidJoinSecret(string? text) => RelayEncoding.TryDecodeExact(text, TunnelProtocol.JoinSecretBytes, out _);
}
