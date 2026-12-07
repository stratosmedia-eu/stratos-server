// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol;

/// <summary>The two fields every relay message starts with; the rest depends on <see cref="Type"/>.</summary>
/// <param name="Version">The protocol version (<c>v</c>), <see cref="RelayProtocol.Version"/>.</param>
/// <param name="Type">The message type (<c>type</c>): 1 to <see cref="RelayProtocol.MaxTypeLength"/> characters of <c>a-z 0-9 . _ -</c>.</param>
public sealed record RelayEnvelope(
    [property: JsonPropertyName("v"), JsonRequired] int Version,
    [property: JsonPropertyName("type"), JsonRequired] string Type);
