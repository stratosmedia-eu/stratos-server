// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;

namespace Stratos.Core.Auth.SecondFactors;

/// <summary>
/// Counts wrong authenticator codes per account, wherever a code is asked for (approving a TV, AUTH-07; the sign-in
/// second factor, 2FA-03), and locks code entry after <see cref="MaxFailures"/> of them: only a successful password
/// sign-in of the account unlocks it. A stolen access token therefore cannot keep guessing codes at any pace.
/// </summary>
/// <remarks>
/// In memory: a server restart clears the counts, which is no help to someone who only holds a token. A right code also
/// clears them.
/// </remarks>
public sealed class SecondFactorAttempts
{
    /// <summary>How many wrong codes in a row lock code entry for the account.</summary>
    public const int MaxFailures = 10;

    private readonly ConcurrentDictionary<Guid, int> _failures = new();

    /// <summary>Tells whether code entry is locked for the account.</summary>
    /// <param name="accountId">The account.</param>
    /// <returns><c>true</c> after <see cref="MaxFailures"/> wrong codes since the last unlock.</returns>
    public bool IsLocked(Guid accountId) => _failures.TryGetValue(accountId, out var count) && count >= MaxFailures;

    /// <summary>Counts a wrong code.</summary>
    /// <param name="accountId">The account.</param>
    public void RecordFailure(Guid accountId) => _failures.AddOrUpdate(accountId, 1, (_, count) => count + 1);

    /// <summary>Clears the count after a right code, or a successful password sign-in (which also unlocks).</summary>
    /// <param name="accountId">The account.</param>
    public void Reset(Guid accountId) => _failures.TryRemove(accountId, out _);
}
