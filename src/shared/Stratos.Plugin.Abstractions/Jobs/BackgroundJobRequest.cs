// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Jobs;

namespace Stratos.Plugin.Abstractions.Jobs;

/// <summary>A job to put into the server's background queue (TRK-01).</summary>
/// <param name="Kind">
/// The kind, which names the <see cref="IBackgroundJobHandler"/> that runs it: lowercase letters, digits, <c>.</c> and
/// <c>-</c>, starting with a letter, at most 100 characters; by convention the plugin's id first (<c>video.trickplay</c>).
/// </param>
/// <param name="ItemId">The item the job is about, if any. Deleting the item deletes its jobs.</param>
/// <param name="Priority">How urgent it is.</param>
/// <param name="Payload">Data the handler needs beyond the item, at most 4,000 characters (JSON, for example). Never secrets: admins see it.</param>
public sealed record BackgroundJobRequest(
    string Kind,
    Guid? ItemId = null,
    BackgroundJobPriority Priority = BackgroundJobPriority.Normal,
    string? Payload = null)
{
    /// <summary>The longest kind.</summary>
    public const int MaxKindLength = 100;

    /// <summary>The longest payload.</summary>
    public const int MaxPayloadLength = 4_000;
}
