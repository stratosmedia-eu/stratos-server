// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>The body of <c>GET /api/v1/system/status/settings</c>: the read-only status visibility switches.</summary>
/// <param name="HomeNetworkCountsEnabled">Whether the home network may see status counts without signing in.</param>
/// <param name="RemoteAccessEnabled">Whether a signed-in server admin may view status from outside the home network.</param>
public sealed record StatusSettingsDto(bool HomeNetworkCountsEnabled, bool RemoteAccessEnabled);
