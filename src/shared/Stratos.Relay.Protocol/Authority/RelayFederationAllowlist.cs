// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json;
using NSec.Cryptography;

namespace Stratos.Relay.Protocol.Authority;

/// <summary>
/// The authority's signed list of relays admitted to the federation (SMRS-03.3, D-32; PROTOCOL.md section 13.4). A relay that is
/// not on the newest list, or is on it with another key, gets no federation service. Removal from the list is the revocation.
/// Only a list whose signature verified exists as an object.
/// </summary>
public sealed class RelayFederationAllowlist
{
    /// <summary>The domain label of the list transcript.</summary>
    public const string DomainLabel = "stratos-relay-federation-v1";

    /// <summary>The most relays one list holds.</summary>
    public const int MaxEntries = 10_000;

    private readonly Dictionary<string, byte[]> _relays;

    private RelayFederationAllowlist(FederationAllowlistDocument document, Dictionary<string, byte[]> relays)
    {
        Document = document;
        _relays = relays;
    }

    /// <summary>Gets when the list was signed, milliseconds since the Unix epoch, UTC.</summary>
    public long IssuedAtMs => Document.IssuedAtMs;

    /// <summary>Gets when the list should be replaced by a newer one.</summary>
    public long ExpiresAtMs => Document.ExpiresAtMs;

    /// <summary>Gets how many relays are admitted.</summary>
    public int Count => _relays.Count;

    /// <summary>Gets the signed document, for storing and passing on unchanged.</summary>
    public FederationAllowlistDocument Document { get; }

    /// <summary>Tells whether a relay is admitted with exactly this identity key.</summary>
    /// <param name="relayId">The relay ID.</param>
    /// <param name="relayKey">The relay's 32-byte Ed25519 identity key, as the relay proved it holds it.</param>
    /// <returns><c>true</c> when the list names the relay with this key.</returns>
    public bool IsAdmitted(string relayId, ReadOnlySpan<byte> relayKey) =>
        relayId is not null && _relays.TryGetValue(relayId, out var key) && CryptographicOperations.FixedTimeEquals(key, relayKey);

    /// <summary>Signs a list. Only the authority calls this.</summary>
    /// <param name="authorityKey">The authority's private key.</param>
    /// <param name="issuedAtMs">The signing time.</param>
    /// <param name="expiresAtMs">When nodes should have a newer list; at most 31 days later.</param>
    /// <param name="relays">The admitted relays: valid relay IDs, each once, with 32-byte keys.</param>
    /// <returns>The signed list.</returns>
    /// <exception cref="ArgumentException">Thrown when a value is out of its form or there are too many entries.</exception>
    public static RelayFederationAllowlist Sign(Key authorityKey, long issuedAtMs, long expiresAtMs, IEnumerable<(string RelayId, ReadOnlyMemory<byte> Key)> relays)
    {
        ArgumentNullException.ThrowIfNull(authorityKey);
        ArgumentNullException.ThrowIfNull(relays);
        var sorted = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (relayId, key) in relays)
        {
            if (!RelayIds.IsValid(relayId) || key.Length != RelayRegistrationTranscript.PublicKeyBytes || !sorted.TryAdd(relayId, key.ToArray()))
            {
                throw new ArgumentException("A relay entry is out of its form or listed twice.", nameof(relays));
            }
        }

        if (sorted.Count > MaxEntries || !SignedListRules.HasValidPeriod(issuedAtMs, expiresAtMs))
        {
            throw new ArgumentException("The list is too long or its period is not valid.");
        }

        var publicKey = authorityKey.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        AdmittedRelayDocument[] entries = [.. sorted.Select(entry => new AdmittedRelayDocument(entry.Key, RelayEncoding.Encode(entry.Value)))];
        var signature = SignatureAlgorithm.Ed25519.Sign(authorityKey, BuildTranscript(publicKey, issuedAtMs, expiresAtMs, entries));
        var document = new FederationAllowlistDocument(1, RelayEncoding.Encode(publicKey), issuedAtMs, expiresAtMs, entries, RelayEncoding.Encode(signature));
        return new(document, new Dictionary<string, byte[]>(sorted, StringComparer.Ordinal));
    }

    /// <summary>Reads a list and verifies its signature.</summary>
    /// <param name="json">The UTF-8 JSON document, at most 4 MiB.</param>
    /// <param name="keys">The trusted authority keys.</param>
    /// <param name="list">The verified list; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the document is in form and signed by a trusted key.</returns>
    public static bool TryRead(ReadOnlySpan<byte> json, RelayAuthorityKeys keys, [NotNullWhen(true)] out RelayFederationAllowlist? list)
    {
        ArgumentNullException.ThrowIfNull(keys);
        list = null;
        var document = SignedListRules.Read(json, AuthorityJsonContext.Default.FederationAllowlistDocument);
        if (document?.Relays is null || document.Relays.Count > MaxEntries
            || !SignedListRules.HasValidPeriod(document.IssuedAtMs, document.ExpiresAtMs)
            || !SignedListRules.TryReadHeader(document.Version, document.AuthorityKey, document.Signature, out var authorityKey, out var signature))
        {
            return false;
        }

        var relays = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        string? previous = null;
        foreach (var entry in document.Relays)
        {
            if (entry is null || !RelayIds.IsValid(entry.RelayId)
                || !RelayEncoding.TryDecodeExact(entry.Key, RelayRegistrationTranscript.PublicKeyBytes, out var key)
                || (previous is not null && string.CompareOrdinal(previous, entry.RelayId) >= 0))
            {
                return false;
            }

            relays.Add(entry.RelayId, key);
            previous = entry.RelayId;
        }

        if (!keys.Verify(authorityKey, BuildTranscript(authorityKey, document.IssuedAtMs, document.ExpiresAtMs, document.Relays), signature))
        {
            return false;
        }

        list = new(document, relays);
        return true;
    }

    /// <summary>Writes the signed document as UTF-8 JSON.</summary>
    /// <returns>The document's bytes.</returns>
    public byte[] ToJson() => JsonSerializer.SerializeToUtf8Bytes(Document, AuthorityJsonContext.Default.FederationAllowlistDocument);

    private static byte[] BuildTranscript(ReadOnlySpan<byte> authorityKey, long issuedAtMs, long expiresAtMs, IReadOnlyList<AdmittedRelayDocument> relays)
    {
        var transcript = new AuthorityTranscript(DomainLabel).Add(authorityKey).Add(issuedAtMs).Add(expiresAtMs).Add(relays.Count);
        foreach (var relay in relays)
        {
            // Every entry was checked before (TryRead) or written here (Sign); a bad one would only make the signature fail.
            transcript.Add(relay.RelayId).Add(RelayEncoding.TryDecodeExact(relay.Key, RelayRegistrationTranscript.PublicKeyBytes, out var key) ? key : []);
        }

        return transcript.ToArray();
    }
}
