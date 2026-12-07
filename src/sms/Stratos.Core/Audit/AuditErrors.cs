// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Audit;

/// <summary>The errors of the audit area. Codes start with <c>audit.</c>.</summary>
public static class AuditErrors
{
    /// <summary>Creates the error for a retention value outside its range.</summary>
    /// <param name="name">The setting.</param>
    /// <param name="min">The lowest allowed number of days.</param>
    /// <param name="max">The highest allowed number of days.</param>
    /// <returns>The error.</returns>
    public static Error InvalidRetention(string name, int min, int max) => Error.Validation(
        "audit.retentionInvalid",
        $"{name} must be between {min} and {max} days.");

    /// <summary>Gets the error for an event type that is not in <see cref="AuditEventTypes"/>.</summary>
    public static Error UnknownEventType { get; } = Error.Validation(
        "audit.eventTypeUnknown",
        "The event type is not in the audit catalogue.");

    /// <summary>Gets the error for a checkpoint file that cannot be read.</summary>
    public static Error CheckpointFileInvalid { get; } = Error.Validation(
        "audit.checkpointFileInvalid",
        "The file is not an audit checkpoint.");

    /// <summary>Creates the error for a checkpoint in a form this server does not know.</summary>
    /// <param name="schemaVersion">The checkpoint's version.</param>
    /// <returns>The error.</returns>
    public static Error CheckpointVersionUnknown(int schemaVersion) => Error.Unprocessable(
        "audit.checkpointVersionUnknown",
        $"The checkpoint has version {schemaVersion}; this server knows version {AuditCheckpoints.SchemaVersion}.");
}
