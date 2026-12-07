// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol.Authority;

/// <summary>The JSON form of a signed revocation list (PROTOCOL.md section 13.3).</summary>
/// <param name="Version">The format version, 1.</param>
/// <param name="AuthorityKey">The signing authority key, 43 characters.</param>
/// <param name="IssuedAtMs">When the list was signed.</param>
/// <param name="ExpiresAtMs">When it should be replaced by a newer one.</param>
/// <param name="Revoked">The revoked serial numbers, 22 characters each, in ascending ordinal order, none twice.</param>
/// <param name="Signature">The authority's signature, 86 characters.</param>
public sealed record RevocationListDocument(
    [property: JsonPropertyName("v"), JsonRequired] int Version,
    [property: JsonPropertyName("authorityKey"), JsonRequired] string AuthorityKey,
    [property: JsonPropertyName("issuedAtMs"), JsonRequired] long IssuedAtMs,
    [property: JsonPropertyName("expiresAtMs"), JsonRequired] long ExpiresAtMs,
    [property: JsonPropertyName("revoked"), JsonRequired] IReadOnlyList<string> Revoked,
    [property: JsonPropertyName("signature"), JsonRequired] string Signature);

/// <summary>The JSON form of a signed federation allowlist (PROTOCOL.md section 13.4).</summary>
/// <param name="Version">The format version, 1.</param>
/// <param name="AuthorityKey">The signing authority key, 43 characters.</param>
/// <param name="IssuedAtMs">When the list was signed.</param>
/// <param name="ExpiresAtMs">When it should be replaced by a newer one.</param>
/// <param name="Relays">The admitted relays, in ascending ordinal order of relay ID, none twice.</param>
/// <param name="Signature">The authority's signature, 86 characters.</param>
public sealed record FederationAllowlistDocument(
    [property: JsonPropertyName("v"), JsonRequired] int Version,
    [property: JsonPropertyName("authorityKey"), JsonRequired] string AuthorityKey,
    [property: JsonPropertyName("issuedAtMs"), JsonRequired] long IssuedAtMs,
    [property: JsonPropertyName("expiresAtMs"), JsonRequired] long ExpiresAtMs,
    [property: JsonPropertyName("relays"), JsonRequired] IReadOnlyList<AdmittedRelayDocument> Relays,
    [property: JsonPropertyName("signature"), JsonRequired] string Signature);

/// <summary>One admitted relay in a <see cref="FederationAllowlistDocument"/>.</summary>
/// <param name="RelayId">The relay ID (section 4.1).</param>
/// <param name="Key">The relay's Ed25519 identity key, 43 characters.</param>
public sealed record AdmittedRelayDocument(
    [property: JsonPropertyName("relayId"), JsonRequired] string RelayId,
    [property: JsonPropertyName("key"), JsonRequired] string Key);
