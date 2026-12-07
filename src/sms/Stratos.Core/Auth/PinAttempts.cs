// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;

namespace Stratos.Core.Auth;

/// <summary>
/// Counts wrong PINs per profile and locks PIN entry after <see cref="PinPolicy.MaxFailures"/> in a row for
/// <see cref="PinPolicy.LockDuration"/> (DECISIONS.md D-16).
/// </summary>
/// <param name="time">The clock.</param>
/// <remarks>
/// Kept in memory, like the other brute-force state: a restart forgets the counts, which only the person who runs
/// the server can cause. A singleton; safe to call from several requests at once.
/// </remarks>
public sealed class PinAttempts(TimeProvider time)
{
    private readonly ConcurrentDictionary<Guid, State> _states = new();

    /// <summary>Tells whether PIN entry for a profile is locked right now.</summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <returns><c>true</c> while the lock lasts.</returns>
    public bool IsLocked(Guid profileId) =>
        _states.TryGetValue(profileId, out var state) && state.LockedUntil is { } until && time.GetUtcNow() < until;

    /// <summary>Records a wrong PIN.</summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <returns><c>true</c> when this failure locked PIN entry.</returns>
    public bool RecordFailure(Guid profileId)
    {
        var now = time.GetUtcNow();
        var state = _states.AddOrUpdate(
            profileId,
            _ => new State(1, null),
            (_, old) =>
            {
                // A lock that ran out starts a new count.
                var failures = old.LockedUntil is { } until && now >= until ? 1 : old.Failures + 1;
                return failures >= PinPolicy.MaxFailures ? new State(0, now + PinPolicy.LockDuration) : new State(failures, null);
            });
        return state.LockedUntil is not null;
    }

    /// <summary>Forgets the failures and the lock of a profile: after the right PIN, a new PIN, or an unlock by the account admin.</summary>
    /// <param name="profileId">The identifier of the profile.</param>
    public void Reset(Guid profileId) => _states.TryRemove(profileId, out _);

    private sealed record State(int Failures, DateTimeOffset? LockedUntil);
}
