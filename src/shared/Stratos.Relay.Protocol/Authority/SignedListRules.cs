// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using NSec.Cryptography;

namespace Stratos.Relay.Protocol.Authority;

/// <summary>What the two signed lists of the authority share: their size cap, period rules and the strict JSON read.</summary>
internal static class SignedListRules
{
    /// <summary>The largest list document a reader accepts, in bytes.</summary>
    public const int MaxDocumentBytes = 4 * 1024 * 1024;

    /// <summary>The longest time a list may be valid for.</summary>
    public static readonly long MaxLifetimeMs = (long)TimeSpan.FromDays(31).TotalMilliseconds;

    public static bool HasValidPeriod(long issuedAtMs, long expiresAtMs) =>
        issuedAtMs >= 0 && expiresAtMs > issuedAtMs && expiresAtMs - issuedAtMs <= MaxLifetimeMs;

    public static T? Read<T>(ReadOnlySpan<byte> json, JsonTypeInfo<T> typeInfo)
        where T : class
    {
        if (json.Length > MaxDocumentBytes)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(json, typeInfo);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static bool TryReadHeader(int version, string authorityKeyText, string signatureText, out byte[] authorityKey, out byte[] signature)
    {
        signature = [];
        if (version != 1 || !RelayEncoding.TryDecodeExact(authorityKeyText, RelayRegistrationTranscript.PublicKeyBytes, out var key)
            || !RelayEncoding.TryDecodeExact(signatureText, SignatureAlgorithm.Ed25519.SignatureSize, out var sig))
        {
            authorityKey = [];
            return false;
        }

        authorityKey = key;
        signature = sig;
        return true;
    }
}
