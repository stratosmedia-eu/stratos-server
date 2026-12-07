// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Preferences;

/// <summary>Reads the stored names of <see cref="PreferenceScope"/> (the <c>preferences.scope</c> column).</summary>
public static class PreferenceScopes
{
    /// <summary>Reads a stored scope name.</summary>
    /// <param name="name">The stored name.</param>
    /// <returns>The scope.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown for a name the table's check constraint does not allow.</exception>
    public static PreferenceScope Parse(string name) => name switch
    {
        "server" => PreferenceScope.Server,
        "account" => PreferenceScope.Account,
        "profile" => PreferenceScope.Profile,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown preference scope."),
    };
}
