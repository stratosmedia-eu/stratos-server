// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Abstractions.Manifests;

/// <summary>
/// The price of a paid plugin. Reserved: in v1 every plugin is free (DECISIONS.md D-05), so a manifest with a price is
/// refused. The field exists so that the format needs no breaking change when paid plugins are decided.
/// </summary>
/// <param name="AmountMinor">The amount in the currency's smallest unit (cents).</param>
/// <param name="Currency">The ISO 4217 code, for example <c>EUR</c>.</param>
public sealed record PluginPrice(long AmountMinor, string Currency);
