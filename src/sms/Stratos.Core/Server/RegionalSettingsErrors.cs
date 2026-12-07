// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Server;

/// <summary>The errors of the server's regional settings. Codes start with <c>regionalSettings.</c>.</summary>
public static class RegionalSettingsErrors
{
    /// <summary>Gets the error for a time zone the server does not know.</summary>
    public static Error TimeZoneInvalid { get; } = Error.Validation(
        "regionalSettings.timeZoneInvalid",
        "A time zone is an IANA name such as Europe/Zagreb.");

    /// <summary>Gets the error for a server language that is not a language tag.</summary>
    public static Error LanguageInvalid { get; } = Error.Validation(
        "regionalSettings.languageInvalid",
        "A language is a tag such as hr or en-GB.");
}
