// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>A registration whose signature the relay verified. The relay still checks the key pin.</summary>
/// <param name="ServerId">The server ID.</param>
/// <param name="PublicKey">The server's Ed25519 public key, 32 bytes.</param>
public sealed record RelayRegistration(Guid ServerId, ReadOnlyMemory<byte> PublicKey);
