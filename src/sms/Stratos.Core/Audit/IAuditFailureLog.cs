// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>Reports a failed audit write; the host logs it (Core has no logging of its own).</summary>
public interface IAuditFailureLog
{
    /// <summary>Called when an entry could not be written.</summary>
    /// <param name="eventType">The event type that was lost.</param>
    /// <param name="exception">What went wrong.</param>
    void WriteFailed(string eventType, Exception exception);
}
