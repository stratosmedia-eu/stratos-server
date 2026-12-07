// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>
/// What a server can do, as <c>GET /api/v1/system/capabilities</c> returns it without authentication (PRAC-01).
/// </summary>
/// <param name="Capabilities">The names of the features that are on, sorted; see <see cref="CapabilityNames"/>.</param>
public sealed record CapabilitiesDto(IReadOnlyList<string> Capabilities);
