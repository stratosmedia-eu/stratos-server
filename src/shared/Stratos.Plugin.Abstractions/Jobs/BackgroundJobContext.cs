// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Abstractions.Jobs;

/// <summary>What a handler gets to run one job (TRK-01).</summary>
/// <param name="JobId">The job.</param>
/// <param name="Kind">Its kind.</param>
/// <param name="ItemId">The item it is about, if any.</param>
/// <param name="Payload">The data it was enqueued with, if any.</param>
/// <param name="Attempt">Which attempt this is, from 1.</param>
/// <param name="Progress">Where the handler reports how far it is, from 0 to 1; admins see it live.</param>
public sealed record BackgroundJobContext(
    Guid JobId,
    string Kind,
    Guid? ItemId,
    string? Payload,
    int Attempt,
    IProgress<double> Progress);
