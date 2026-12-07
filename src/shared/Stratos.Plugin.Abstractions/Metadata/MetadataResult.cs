// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;

namespace Stratos.Plugin.Abstractions.Metadata;

/// <summary>
/// The answer of a metadata provider. The three expected outcomes are values, not exceptions: a provider
/// throws only when something is wrong that it did not expect.
/// </summary>
public sealed record MetadataResult
{
    private MetadataResult(MetadataStatus status, ItemMetadata? metadata, string? reason)
    {
        Status = status;
        Metadata = metadata;
        Reason = reason;
    }

    /// <summary>Gets how the lookup ended.</summary>
    public MetadataStatus Status { get; }

    /// <summary>Gets what the source knows; set exactly when <see cref="Status"/> is <see cref="MetadataStatus.Found"/>.</summary>
    public ItemMetadata? Metadata { get; }

    /// <summary>
    /// Gets a short explanation for the server log when the source was unavailable ("no API key configured").
    /// It must not contain secrets.
    /// </summary>
    public string? Reason { get; }

    /// <summary>Gets a value indicating whether the source knew the item.</summary>
    [MemberNotNullWhen(true, nameof(Metadata))]
    public bool IsFound => Status == MetadataStatus.Found;

    /// <summary>The source knows the item.</summary>
    /// <param name="metadata">What it knows.</param>
    /// <returns>A result with status <see cref="MetadataStatus.Found"/>.</returns>
    public static MetadataResult Found(ItemMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        return new(MetadataStatus.Found, metadata, null);
    }

    /// <summary>The source was asked and does not know the item.</summary>
    /// <returns>A result with status <see cref="MetadataStatus.NotFound"/>.</returns>
    public static MetadataResult NotFound() => new(MetadataStatus.NotFound, null, null);

    /// <summary>The source could not be asked now.</summary>
    /// <param name="reason">A short explanation for the server log, without secrets.</param>
    /// <returns>A result with status <see cref="MetadataStatus.Unavailable"/>.</returns>
    public static MetadataResult Unavailable(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new(MetadataStatus.Unavailable, null, reason);
    }
}
