// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;

namespace Stratos.Relay.Protocol.Stun;

/// <summary>The outcome of a <see cref="NatMappingCheck"/>.</summary>
/// <param name="Mapping">The verdict.</param>
/// <param name="First">What the first relay saw, or <c>null</c> when it did not answer.</param>
/// <param name="Second">What the second relay saw, or <c>null</c> when it did not answer.</param>
public sealed record NatMappingResult(NatMapping Mapping, IPEndPoint? First, IPEndPoint? Second);
