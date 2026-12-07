// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol.Authority;

/// <summary>A server owner's registration with the authority (<c>POST /authority/v1/registrations</c>, section 13.5).</summary>
/// <param name="ServerId">The server ID, lowercase 36 characters.</param>
/// <param name="PublicKey">The server's Ed25519 key, 43 characters.</param>
/// <param name="Email">The owner's e-mail address; the authority sends the 6-digit code there.</param>
/// <param name="TimestampMs">When the server signed.</param>
/// <param name="Signature">The server key's signature over the registration transcript, 86 characters.</param>
public sealed record AuthorityRegistrationRequest(
    [property: JsonPropertyName("serverId"), JsonRequired] string ServerId,
    [property: JsonPropertyName("publicKey"), JsonRequired] string PublicKey,
    [property: JsonPropertyName("email"), JsonRequired] string Email,
    [property: JsonPropertyName("timestampMs"), JsonRequired] long TimestampMs,
    [property: JsonPropertyName("signature"), JsonRequired] string Signature);

/// <summary>A renewal (<c>POST /authority/v1/renewals</c>): the current certificate's key signs for the next one.</summary>
/// <param name="Certificate">The current certificate, still valid and not revoked.</param>
/// <param name="NewPublicKey">The key of the next certificate (the same key or a new one), 43 characters.</param>
/// <param name="TimestampMs">When the server signed.</param>
/// <param name="Signature">The current key's signature over the renewal transcript.</param>
/// <param name="NewKeySignature">The new key's signature over the same transcript (proof that the server holds it).</param>
public sealed record AuthorityRenewalRequest(
    [property: JsonPropertyName("certificate"), JsonRequired] string Certificate,
    [property: JsonPropertyName("newPublicKey"), JsonRequired] string NewPublicKey,
    [property: JsonPropertyName("timestampMs"), JsonRequired] long TimestampMs,
    [property: JsonPropertyName("signature"), JsonRequired] string Signature,
    [property: JsonPropertyName("newKeySignature"), JsonRequired] string NewKeySignature);

/// <summary>An owner's request to revoke a server's certificates (<c>POST /authority/v1/revocations</c>); needs no key.</summary>
/// <param name="ServerId">The server ID.</param>
/// <param name="Email">The e-mail address the server was registered with.</param>
public sealed record AuthorityRevocationRequest(
    [property: JsonPropertyName("serverId"), JsonRequired] string ServerId,
    [property: JsonPropertyName("email"), JsonRequired] string Email);

/// <summary>The answer to a request that waits for an e-mailed code.</summary>
/// <param name="RequestId">The ID to confirm with, a UUID.</param>
public sealed record AuthorityRequestAccepted([property: JsonPropertyName("requestId"), JsonRequired] string RequestId);

/// <summary>The confirmation of a request with the 6-digit code from the e-mail.</summary>
/// <param name="Code">Six digits.</param>
public sealed record AuthorityCodeConfirmation([property: JsonPropertyName("code"), JsonRequired] string Code);

/// <summary>A certificate the authority issued.</summary>
/// <param name="Certificate">The certificate's text form (236 characters).</param>
public sealed record AuthorityCertificateIssued([property: JsonPropertyName("certificate"), JsonRequired] string Certificate);
