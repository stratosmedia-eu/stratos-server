// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>Who did the audited action.</summary>
public enum AuditActorKind
{
    /// <summary>A signed-in profile without server administration.</summary>
    User,

    /// <summary>A server admin.</summary>
    Admin,

    /// <summary>The server itself (start, stop, retention).</summary>
    System,

    /// <summary>The admin command line on the server's machine.</summary>
    Cli,

    /// <summary>Nobody was signed in.</summary>
    Anonymous,
}
