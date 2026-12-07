// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>Where a server's registration on one relay stands (<see cref="RelayServerSet.GetStatus"/>).</summary>
/// <param name="RelayId">The relay's ID.</param>
/// <param name="IsRegistered">Whether the server is registered there right now.</param>
/// <param name="LastErrorCode">The code of the last error that relay sent or this side refused with, or <c>null</c>.</param>
public sealed record RelayRegistrationStatus(string RelayId, bool IsRegistered, string? LastErrorCode);
