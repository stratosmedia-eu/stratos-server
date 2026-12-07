// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;

namespace Stratos.Core.Jobs;

/// <summary>How far the running jobs are, as their handlers last reported it. Kept in memory only.</summary>
public sealed class BackgroundJobProgress
{
    private readonly ConcurrentDictionary<Guid, double> _progress = new();

    /// <summary>Gets how far a job is.</summary>
    /// <param name="jobId">The job.</param>
    /// <returns>From 0 to 1, or <c>null</c> when it is not running or never reported.</returns>
    public double? Get(Guid jobId) => _progress.TryGetValue(jobId, out var value) ? value : null;

    /// <summary>Records how far a job is.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="value">The progress; values outside 0 to 1 are clamped, and not-a-number is ignored.</param>
    public void Set(Guid jobId, double value)
    {
        if (!double.IsNaN(value))
        {
            _progress[jobId] = Math.Clamp(value, 0, 1);
        }
    }

    /// <summary>Forgets a job that stopped running.</summary>
    /// <param name="jobId">The job.</param>
    public void Remove(Guid jobId) => _progress.TryRemove(jobId, out _);
}
