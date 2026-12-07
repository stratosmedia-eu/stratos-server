// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Preferences;

/// <summary>Where a preference is set; a narrower scope wins over a wider one (server, then account, then profile).</summary>
public enum PreferenceScope
{
    /// <summary>The server's default for everyone.</summary>
    Server,

    /// <summary>One account's default for its profiles.</summary>
    Account,

    /// <summary>One profile's own choice.</summary>
    Profile,
}
