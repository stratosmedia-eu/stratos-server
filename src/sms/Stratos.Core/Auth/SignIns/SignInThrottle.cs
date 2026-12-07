// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;

namespace Stratos.Core.Auth.SignIns;

/// <summary>
/// Slows down password guessing without ever locking anyone out (DECISIONS.md D-16): after a few failed sign-ins the next
/// attempt has to wait, and the wait doubles with every further failure up to a minute.
/// </summary>
/// <param name="time">The clock.</param>
/// <remarks>
/// <para>Two counters per attempt, both by the e-mail address as typed (also for addresses without an account, so the
/// answers do not tell which exist):</para>
/// <list type="bullet">
/// <item><description><b>account and network address</b>: <see cref="FreeFailuresPerAddress"/> free failures
/// (<see cref="FreeFailuresPerRemoteAddress"/> from outside the home network, NET1-04), then the delay; a success from
/// that address clears it;</description></item>
/// <item><description><b>account, from anywhere</b>: <see cref="FreeFailuresPerAccount"/> free failures, then the delay; a
/// success does not clear it (otherwise a guesser would gain new tries whenever the owner signs in), it fades
/// <see cref="Forget"/> after the last failure.</description></item>
/// </list>
/// <para>The per-address limit of the HTTP layer (HOST-05) comes on top. In memory: a restart clears the counters.</para>
/// </remarks>
public sealed class SignInThrottle(TimeProvider time)
{
    /// <summary>Failed sign-ins from one address to one account before the delay starts.</summary>
    public const int FreeFailuresPerAddress = 5;

    /// <summary>Failed sign-ins from one address outside the home network to one account before the delay starts (NET1-04).</summary>
    public const int FreeFailuresPerRemoteAddress = 3;

    /// <summary>Failed sign-ins to one account from all addresses together before the delay starts.</summary>
    public const int FreeFailuresPerAccount = 20;

    /// <summary>The most entries kept; beyond it, entries older than <see cref="Forget"/> are dropped first.</summary>
    private const int MaxEntries = 100_000;

    private readonly ConcurrentDictionary<string, State> _states = new(StringComparer.Ordinal);

    /// <summary>Gets the longest delay.</summary>
    public static TimeSpan MaxDelay { get; } = TimeSpan.FromMinutes(1);

    /// <summary>Gets how long after its last failure a counter is forgotten.</summary>
    public static TimeSpan Forget { get; } = TimeSpan.FromMinutes(15);

    /// <summary>Tells how long the next attempt has to wait.</summary>
    /// <param name="email">The e-mail address as typed.</param>
    /// <param name="address">The caller's network address, or <c>null</c> when unknown.</param>
    /// <param name="isRemote">Whether the caller is outside the home network: it gets fewer free failures.</param>
    /// <returns><see cref="TimeSpan.Zero"/> when the attempt may go ahead.</returns>
    public TimeSpan RetryAfter(string email, string? address, bool isRemote = false)
    {
        var now = time.GetUtcNow();
        var pair = Wait(PairKey(email, address), isRemote ? FreeFailuresPerRemoteAddress : FreeFailuresPerAddress, now);
        var account = Wait(AccountKey(email), FreeFailuresPerAccount, now);
        return pair > account ? pair : account;
    }

    /// <summary>Counts a failed sign-in.</summary>
    /// <param name="email">The e-mail address as typed.</param>
    /// <param name="address">The caller's network address, or <c>null</c>.</param>
    public void RecordFailure(string email, string? address)
    {
        var now = time.GetUtcNow();
        if (_states.Count >= MaxEntries)
        {
            foreach (var (key, state) in _states)
            {
                if (now - state.LastFailure >= Forget)
                {
                    _states.TryRemove(key, out _);
                }
            }
        }

        foreach (var key in new[] { PairKey(email, address), AccountKey(email) })
        {
            _states.AddOrUpdate(
                key,
                _ => new State(1, now),
                (_, old) => now - old.LastFailure >= Forget ? new State(1, now) : new State(old.Failures + 1, now));
        }
    }

    /// <summary>Clears the counter of this account from this address after a successful sign-in.</summary>
    /// <param name="email">The e-mail address as typed.</param>
    /// <param name="address">The caller's network address, or <c>null</c>.</param>
    public void RecordSuccess(string email, string? address) => _states.TryRemove(PairKey(email, address), out _);

    private static string AccountKey(string email) => "a|" + email.Trim().ToLowerInvariant();

    private static string PairKey(string email, string? address) => "p|" + (address ?? "?") + "|" + email.Trim().ToLowerInvariant();

    private TimeSpan Wait(string key, int free, DateTimeOffset now)
    {
        if (!_states.TryGetValue(key, out var state) || state.Failures < free || now - state.LastFailure >= Forget)
        {
            return TimeSpan.Zero;
        }

        var exponent = Math.Min(state.Failures - free, 10);
        var delay = TimeSpan.FromSeconds(1 << exponent);
        delay = delay > MaxDelay ? MaxDelay : delay;
        var remaining = state.LastFailure + delay - now;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    private sealed record State(int Failures, DateTimeOffset LastFailure);
}
