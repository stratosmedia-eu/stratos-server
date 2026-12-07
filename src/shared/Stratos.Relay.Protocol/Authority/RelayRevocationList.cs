// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using NSec.Cryptography;

namespace Stratos.Relay.Protocol.Authority;

/// <summary>
/// The authority's signed list of revoked server certificates (SMRS-03.2, PROTOCOL.md section 13.3). Only a list whose signature
/// verified against the trusted keys exists as an object: <see cref="TryRead"/> checks the form and the signature together.
/// </summary>
public sealed class RelayRevocationList
{
    /// <summary>The domain label of the list transcript.</summary>
    public const string DomainLabel = "stratos-relay-revocations-v1";

    /// <summary>The most serial numbers one list holds.</summary>
    public const int MaxEntries = 100_000;

    private readonly HashSet<string> _revoked;

    private RelayRevocationList(RevocationListDocument document, HashSet<string> revoked)
    {
        Document = document;
        _revoked = revoked;
    }

    /// <summary>Gets when the list was signed, milliseconds since the Unix epoch, UTC.</summary>
    public long IssuedAtMs => Document.IssuedAtMs;

    /// <summary>Gets when the list should be replaced by a newer one.</summary>
    public long ExpiresAtMs => Document.ExpiresAtMs;

    /// <summary>Gets how many serial numbers are on the list.</summary>
    public int Count => _revoked.Count;

    /// <summary>Gets the signed document, for storing and passing on unchanged.</summary>
    public RevocationListDocument Document { get; }

    /// <summary>Tells whether a serial number is revoked.</summary>
    /// <param name="serial">The 16-byte serial number.</param>
    /// <returns><c>true</c> when it is on the list.</returns>
    public bool Contains(ReadOnlySpan<byte> serial) => _revoked.Contains(RelayEncoding.Encode(serial));

    /// <summary>Signs a list. Only the authority calls this.</summary>
    /// <param name="authorityKey">The authority's private key.</param>
    /// <param name="issuedAtMs">The signing time.</param>
    /// <param name="expiresAtMs">When nodes should have a newer list; at most 31 days later.</param>
    /// <param name="serials">The revoked serial numbers, 16 bytes each; order and duplicates do not matter.</param>
    /// <returns>The signed list.</returns>
    /// <exception cref="ArgumentException">Thrown when a value is out of its form or there are too many entries.</exception>
    public static RelayRevocationList Sign(Key authorityKey, long issuedAtMs, long expiresAtMs, IEnumerable<ReadOnlyMemory<byte>> serials)
    {
        ArgumentNullException.ThrowIfNull(authorityKey);
        ArgumentNullException.ThrowIfNull(serials);
        var texts = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var serial in serials)
        {
            if (serial.Length != RelayCertificate.SerialBytes)
            {
                throw new ArgumentException("A serial number has the wrong length.", nameof(serials));
            }

            texts.Add(RelayEncoding.Encode(serial.Span));
        }

        if (texts.Count > MaxEntries || !SignedListRules.HasValidPeriod(issuedAtMs, expiresAtMs))
        {
            throw new ArgumentException("The list is too long or its period is not valid.");
        }

        var publicKey = authorityKey.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        string[] revoked = [.. texts];
        var signature = SignatureAlgorithm.Ed25519.Sign(authorityKey, BuildTranscript(publicKey, issuedAtMs, expiresAtMs, revoked));
        var document = new RevocationListDocument(1, RelayEncoding.Encode(publicKey), issuedAtMs, expiresAtMs, revoked, RelayEncoding.Encode(signature));
        return new(document, [.. revoked]);
    }

    /// <summary>Reads a list and verifies its signature.</summary>
    /// <param name="json">The UTF-8 JSON document, at most 4 MiB.</param>
    /// <param name="keys">The trusted authority keys.</param>
    /// <param name="list">The verified list; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the document is in form and signed by a trusted key.</returns>
    public static bool TryRead(ReadOnlySpan<byte> json, RelayAuthorityKeys keys, [NotNullWhen(true)] out RelayRevocationList? list)
    {
        ArgumentNullException.ThrowIfNull(keys);
        list = null;
        var document = SignedListRules.Read(json, AuthorityJsonContext.Default.RevocationListDocument);
        if (document?.Revoked is null || document.Revoked.Count > MaxEntries
            || !SignedListRules.HasValidPeriod(document.IssuedAtMs, document.ExpiresAtMs)
            || !SignedListRules.TryReadHeader(document.Version, document.AuthorityKey, document.Signature, out var authorityKey, out var signature))
        {
            return false;
        }

        var revoked = new HashSet<string>(StringComparer.Ordinal);
        string? previous = null;
        foreach (var serial in document.Revoked)
        {
            // Strictly ascending: one canonical spelling of each list, no entry twice.
            if (!RelayEncoding.TryDecodeExact(serial, RelayCertificate.SerialBytes, out _)
                || (previous is not null && string.CompareOrdinal(previous, serial) >= 0))
            {
                return false;
            }

            revoked.Add(serial);
            previous = serial;
        }

        if (!keys.Verify(authorityKey, BuildTranscript(authorityKey, document.IssuedAtMs, document.ExpiresAtMs, document.Revoked), signature))
        {
            return false;
        }

        list = new(document, revoked);
        return true;
    }

    /// <summary>Writes the signed document as UTF-8 JSON.</summary>
    /// <returns>The document's bytes.</returns>
    public byte[] ToJson() => JsonSerializer.SerializeToUtf8Bytes(Document, AuthorityJsonContext.Default.RevocationListDocument);

    private static byte[] BuildTranscript(ReadOnlySpan<byte> authorityKey, long issuedAtMs, long expiresAtMs, IReadOnlyList<string> revoked)
    {
        var serials = new byte[revoked.Count * RelayCertificate.SerialBytes];
        for (var i = 0; i < revoked.Count; i++)
        {
            // Every entry was checked before (TryRead) or written here (Sign); a bad one would only make the signature fail.
            if (RelayEncoding.TryDecodeExact(revoked[i], RelayCertificate.SerialBytes, out var serial))
            {
                serial.CopyTo(serials, i * RelayCertificate.SerialBytes);
            }
        }

        return new AuthorityTranscript(DomainLabel).Add(authorityKey).Add(issuedAtMs).Add(expiresAtMs).Add(revoked.Count).Add(serials).ToArray();
    }
}
