// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;

namespace Stratos.Core.Auth.SignIns;

/// <summary>
/// The sign-ins that ended in the last <see cref="SignInLifetimes.RevocationMemory"/>, so that their access tokens stop
/// working at once instead of at their expiry (DECISIONS.md D-16).
/// </summary>
/// <param name="time">The clock.</param>
/// <remarks>
/// In memory: a restart forgets the list, which leaves an ended sign-in's access tokens working for at most their
/// remaining 15 minutes (accepted in D-16). A singleton; safe to call from several requests at once.
/// </remarks>
public sealed class RevokedSignIns(TimeProvider time)
{
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _until = new();
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _profiles = new();

    /// <summary>Remembers that a sign-in ended.</summary>
    /// <param name="signInId">The sign-in.</param>
    public void Add(Guid signInId)
    {
        var now = time.GetUtcNow();
        _until[signInId] = now + SignInLifetimes.RevocationMemory;

        Forget(now);
    }

    /// <summary>
    /// Remembers that what let devices in to a profile no longer holds (its PIN was set or changed, it was deleted or
    /// lost a right, SEC-R4 M1): every access token for that profile issued until now stops working, whichever sign-in
    /// it belongs to (also one that has moved on to another profile since), and the sign-ins themselves go on.
    /// </summary>
    /// <param name="profileId">The profile.</param>
    public void EndProfileTokens(Guid profileId)
    {
        var now = time.GetUtcNow();
        _profiles[profileId] = now;
        Forget(now);
    }

    /// <summary>Tells whether a sign-in ended recently.</summary>
    /// <param name="signInId">The sign-in of an access token.</param>
    /// <returns><c>true</c> when its access tokens must be refused.</returns>
    public bool Contains(Guid signInId) =>
        _until.TryGetValue(signInId, out var until) && time.GetUtcNow() < until;

    /// <summary>Tells whether an access token must be refused: its sign-in ended, or its profile's tokens were ended after it was issued.</summary>
    /// <param name="signInId">The sign-in of the access token.</param>
    /// <param name="profileId">The profile of the access token, or <c>null</c> for a token without one.</param>
    /// <param name="issuedAt">When the token was issued, to the millisecond.</param>
    /// <returns><c>true</c> when the token must be refused.</returns>
    /// <remarks>
    /// Compared to the millisecond; a token issued in the same millisecond as the end is refused. The caller passes a
    /// token without a precise issue time as issued at the start of its <c>iat</c> second, so it is refused when in doubt.
    /// </remarks>
    public bool Contains(Guid signInId, Guid? profileId, DateTimeOffset issuedAt) =>
        Contains(signInId)
        || (profileId is { } profile
            && _profiles.TryGetValue(profile, out var endedAt)
            && time.GetUtcNow() < endedAt + SignInLifetimes.RevocationMemory
            && issuedAt.ToUnixTimeMilliseconds() <= endedAt.ToUnixTimeMilliseconds());

    // Forget what no access token can still be valid for; cheap, and it keeps the lists small.
    private void Forget(DateTimeOffset now)
    {
        foreach (var (id, until) in _until)
        {
            if (until <= now)
            {
                _until.TryRemove(id, out _);
            }
        }

        foreach (var (profileId, endedAt) in _profiles)
        {
            if (endedAt + SignInLifetimes.RevocationMemory <= now)
            {
                _profiles.TryRemove(profileId, out _);
            }
        }
    }
}
