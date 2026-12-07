// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>Which part of the audit trail an entry belongs to (D-33).</summary>
public enum AuditTrail
{
    /// <summary>The basic trail: always on, security and administration events.</summary>
    Basic,

    /// <summary>The extended trail: optional, off by default.</summary>
    Extended,
}
