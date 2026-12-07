// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>The most profiles one account may have on this server.</summary>
/// <param name="MaxProfiles">The limit, from 1 to 100; 20 when the server admin set none.</param>
public sealed record ProfileLimitSettingDto(int MaxProfiles);
