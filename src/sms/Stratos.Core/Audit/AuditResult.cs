// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>How the audited action ended.</summary>
public enum AuditResult
{
    /// <summary>It was done.</summary>
    Success,

    /// <summary>It failed (a wrong password, an error).</summary>
    Failure,

    /// <summary>It was refused for lack of permission.</summary>
    Denied,
}
