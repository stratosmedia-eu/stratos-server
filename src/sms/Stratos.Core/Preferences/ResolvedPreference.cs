// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Preferences;

/// <summary>A preference value and the scope it came from.</summary>
/// <param name="Key">The preference key.</param>
/// <param name="Value">The stored value (JSON text where the setting is a list).</param>
/// <param name="Scope">The scope that set the value.</param>
public sealed record ResolvedPreference(string Key, string Value, PreferenceScope Scope);
