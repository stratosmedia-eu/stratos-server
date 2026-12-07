// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>Source-generated JSON metadata of the tunnel messages, with the options of the signaling messages (D-43).</summary>
[JsonSerializable(typeof(ClientTunnel))]
[JsonSerializable(typeof(TunnelOpen))]
[JsonSerializable(typeof(TunnelRefuse))]
[JsonSerializable(typeof(ServerJoin))]
[JsonSerializable(typeof(TunnelReady))]
[JsonSerializable(typeof(TunnelClose))]
[JsonSourceGenerationOptions(
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    AllowDuplicateProperties = false,
    MaxDepth = RelayProtocol.MaxJsonDepth)]
internal sealed partial class TunnelJsonContext : JsonSerializerContext;
