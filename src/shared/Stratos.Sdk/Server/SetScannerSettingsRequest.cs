// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>The request that changes the scanner trap settings (SEC-08).</summary>
/// <remarks>Both fields are required: the server answers 400 when one is missing (an empty body must not switch the traps off).</remarks>
/// <param name="Enabled">Whether the traps and blocks are on; required.</param>
/// <param name="BlockDays">How many days a trapped caller stays blocked, 0 to 9999; 0 means until removed; required.</param>
public sealed record SetScannerSettingsRequest(bool? Enabled = null, int? BlockDays = null);
