// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Stun;

/// <summary>One attribute (type, length, value) of a parsed STUN message; named "field" because .NET reserves the "Attribute" suffix.</summary>
/// <param name="Type">The attribute type.</param>
/// <param name="Value">The value without its padding.</param>
public sealed record StunField(ushort Type, ReadOnlyMemory<byte> Value);
