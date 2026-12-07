// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>The settings of the scanner traps and temporary blocks (SEC-08).</summary>
/// <param name="Enabled">Whether the traps and blocks are on. Off: probe paths get the plain 404 at once and nobody is blocked.</param>
/// <param name="BlockDays">How many days a caller that hit a trap stays blocked, 0 to 9999; 0 means until an admin removes the block or the server restarts.</param>
public sealed record ScannerSettingsDto(bool Enabled, int BlockDays);
