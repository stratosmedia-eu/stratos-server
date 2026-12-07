// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>The optional fields of an audit write.</summary>
public sealed record AuditWriteOptions
{
    /// <summary>Gets the short reason code.</summary>
    public string? ReasonCode { get; init; }

    /// <summary>Gets the account that did it.</summary>
    public Guid? ActorId { get; init; }

    /// <summary>Gets the profile that did it.</summary>
    public Guid? ProfileId { get; init; }

    /// <summary>Gets the kind of object acted on.</summary>
    public string? SubjectType { get; init; }

    /// <summary>Gets the object acted on.</summary>
    public Guid? SubjectId { get; init; }

    /// <summary>Gets the source address. The writer stores it truncated (IPv4 /24, IPv6 /48), the form the hash covers.</summary>
    public string? SourceIp { get; init; }

    /// <summary>
    /// Gets the full source address, kept only for <see cref="AuditEventTypes.SignInFailed"/> (outside the hash, cleared by the
    /// retention job after its 30 days); ignored for every other event. When <see cref="SourceIp"/> is absent its truncated form
    /// comes from this address.
    /// </summary>
    public string? FullSourceIp { get; init; }

    /// <summary>Gets the client family.</summary>
    public string? ClientFamily { get; init; }

    /// <summary>Gets the correlation ID; a new one is made when absent.</summary>
    public Guid? CorrelationId { get; init; }

    /// <summary>Gets the details as a JSON object text; <c>{}</c> when absent.</summary>
    public string? DetailsJson { get; init; }
}
