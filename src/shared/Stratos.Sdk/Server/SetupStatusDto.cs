// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>
/// What a caller needs to know to run the first-run setup. Returned by <c>GET /api/v1/setup/status</c> without
/// authentication, <b>only while the server has no account</b>: afterwards the setup endpoints answer 404, and
/// <see cref="ServerInfoDto.SetupRequired"/> is how a client tells the two states apart.
/// </summary>
/// <param name="CodeRequired">
/// Whether this caller has to send the one-time setup code with <c>POST /api/v1/setup/admin</c>. It is
/// <c>false</c> for a caller on the server's own machine.
/// </param>
/// <param name="ServerTime">
/// The server's clock, in UTC. The wizard compares it with the device's clock and warns when they differ; it never
/// sets the server's clock.
/// </param>
/// <param name="CodeExpiresAt">
/// When the setup code of this start of the server stops working, in UTC; a restart of the server creates a new one.
/// </param>
public sealed record SetupStatusDto(bool CodeRequired, DateTimeOffset ServerTime, DateTimeOffset CodeExpiresAt);
