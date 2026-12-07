// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;

namespace Stratos.Core.Auth.SignIns;

/// <summary>
/// Takes a profile away from the devices signed in to it, when what let them in no longer holds: a PIN was set or
/// changed, the profile was deleted, or it lost the account-admin right (SEC-R4, M1). The profile's start tokens end too
/// (GAPS #126), so a device set to start in it asks for the profile again.
/// </summary>
/// <param name="store">Detaches the native sign-ins and ends the compatible ones.</param>
/// <param name="revoked">Refuses their access tokens for the profile at once.</param>
/// <param name="time">The clock.</param>
/// <param name="startTokens">Removes the profile's start tokens on every sign-in.</param>
/// <remarks>
/// A native device keeps its sign-in and chooses a profile again (with the PIN, where there is one); a Jellyfin app,
/// which has no profile step, signs in again. Their access tokens for the profile stop working at once, not when they expire.
/// </remarks>
public sealed class ProfileSignIns(ISignInStore store, RevokedSignIns revoked, TimeProvider time, IStartProfileTokenStore startTokens)
{
    /// <summary>Detaches every active sign-in from the profile.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the sign-ins are detached.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task DetachAsync(Guid profileId, CancellationToken cancellationToken = default)
    {
        // The tokens are ended before and after the store's change. A refresh or a profile choice reads the sign-in
        // again after its own write, so it sees the change, unless that read came just before the store's change and
        // its token is issued just after the second mark: a window of milliseconds, accepted (SEC-04 report).
        revoked.EndProfileTokens(profileId);
        await startTokens.DeleteForProfileAsync(profileId, cancellationToken).ConfigureAwait(false);
        await store.DetachProfileAsync(profileId, time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        revoked.EndProfileTokens(profileId);
    }

    /// <summary>
    /// Detaches the sign-ins of every profile of the account that has no PIN: the account has just started to require a
    /// PIN for every profile (PROF-12), so a device that chose such a profile has to choose it again, and set its PIN first.
    /// </summary>
    /// <param name="account">The account as it is now, with its kids profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the sign-ins are detached.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task DetachUnprotectedAsync(Account account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        foreach (var profile in account.Profiles.Where(each => each.PinHash is null))
        {
            await DetachAsync(profile.Id, cancellationToken).ConfigureAwait(false);
        }
    }
}
