// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol;

/// <summary>Source-generated JSON metadata of the relay messages, so nothing is found by reflection (D-43).</summary>
[JsonSerializable(typeof(RelayEnvelope))]
[JsonSerializable(typeof(RelayHello))]
[JsonSerializable(typeof(ServerRegister))]
[JsonSerializable(typeof(RelayWelcome))]
[JsonSerializable(typeof(ServerClients))]
[JsonSerializable(typeof(RelayErrorMessage))]
[JsonSerializable(typeof(ClientConnect))]
[JsonSerializable(typeof(RelayConnected))]
[JsonSerializable(typeof(SessionOpen))]
[JsonSerializable(typeof(SignalOffer))]
[JsonSerializable(typeof(SignalAnswer))]
[JsonSerializable(typeof(SignalCandidates))]
[JsonSerializable(typeof(PunchStart))]
[JsonSerializable(typeof(SessionClose))]
[JsonSourceGenerationOptions(
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    AllowDuplicateProperties = false,
    MaxDepth = RelayProtocol.MaxJsonDepth)]
internal sealed partial class RelayJsonContext : JsonSerializerContext;
