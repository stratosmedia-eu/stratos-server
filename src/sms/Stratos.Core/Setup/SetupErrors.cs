// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Setup;

/// <summary>The errors of the first-run setup. Codes start with <c>setup.</c>.</summary>
public static class SetupErrors
{
    /// <summary>
    /// Gets the error for a setup on a server that already has its admin account. The HTTP API answers it as a plain
    /// 404: a server that is set up has no setup API.
    /// </summary>
    public static Error AlreadyCompleted { get; } = Error.Conflict(
        "setup.alreadyCompleted",
        "This server is already set up. Sign in with its admin account.");

    /// <summary>Gets the error for a missing or wrong one-time setup code.</summary>
    public static Error CodeInvalid { get; } = Error.Forbidden(
        "setup.codeInvalid",
        "Enter the setup code from the server's log, or from the file setup-code.txt in its data directory.");

    /// <summary>
    /// Gets the error for a setup call from outside the home network (NET1-04). A server that waits for its setup is
    /// set up from the home network, over an SSH tunnel, or with <c>Stratos:Security:AllowRemoteSetup</c> (a server in a
    /// data centre).
    /// </summary>
    public static Error RemoteCaller { get; } = Error.Forbidden(
        "setup.remoteCaller",
        "Set up this server from your home network.");

    /// <summary>Gets the error for a caller from another machine after the setup code of this start has run out.</summary>
    public static Error CodeExpired { get; } = Error.Forbidden(
        "setup.codeExpired",
        "The setup code has expired. Restart the server to get a new one.");
}
