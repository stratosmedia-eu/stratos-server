// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol.Authority;

/// <summary>Source-generated JSON for the authority's documents and HTTP messages (D-43: no reflection).</summary>
[JsonSerializable(typeof(RevocationListDocument))]
[JsonSerializable(typeof(FederationAllowlistDocument))]
[JsonSerializable(typeof(AuthorityRegistrationRequest))]
[JsonSerializable(typeof(AuthorityRenewalRequest))]
[JsonSerializable(typeof(AuthorityRevocationRequest))]
[JsonSerializable(typeof(AuthorityRequestAccepted))]
[JsonSerializable(typeof(AuthorityCodeConfirmation))]
[JsonSerializable(typeof(AuthorityCertificateIssued))]
[JsonSourceGenerationOptions(
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    AllowDuplicateProperties = false,
    MaxDepth = RelayProtocol.MaxJsonDepth)]
public sealed partial class AuthorityJsonContext : JsonSerializerContext;
