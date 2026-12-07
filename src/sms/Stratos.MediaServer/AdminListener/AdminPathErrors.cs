// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.MediaServer.AdminListener;

/// <summary>The errors of choosing the path of the web admin (SEC-08.4).</summary>
internal static class AdminPathErrors
{
    /// <summary>The path has the wrong shape.</summary>
    public static Error Invalid { get; } = Error.Validation(
        "adminPath.invalid",
        "Use letters, digits and dashes only, at least 6 and at most 64 characters, not starting or ending with a dash.");

    /// <summary>The path is a name that scanners try first or one the server uses itself.</summary>
    public static Error TooCommon { get; } = Error.Validation(
        "adminPath.tooCommon",
        "Choose a name that is hard to guess; common names such as admin, manage or dashboard are not accepted.");
}
