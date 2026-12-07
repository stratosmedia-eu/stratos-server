// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>A client's connect request whose signature the relay verified. The relay still checks the server's allowed keys.</summary>
/// <param name="ServerId">The server the client asks for.</param>
/// <param name="ClientKey">The client's Ed25519 public key, 32 bytes.</param>
public sealed record RelayConnectRequest(Guid ServerId, ReadOnlyMemory<byte> ClientKey);
