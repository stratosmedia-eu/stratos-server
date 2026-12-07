// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth.SignIns;

/// <summary>
/// Stores devices, sign-ins, and refresh tokens. The rotation steps are single statements guarded by the token's state,
/// so two requests with the same token at the same moment cannot both rotate it.
/// </summary>
public interface ISignInStore
{
    /// <summary>Stores a device, or updates its name, client, version, and last-seen time when the account already has it.</summary>
    /// <param name="device">The device as the client describes it now.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the device is stored.</returns>
    Task UpsertDeviceAsync(Device device, CancellationToken cancellationToken = default);

    /// <summary>Stores a new sign-in with its first refresh token.</summary>
    /// <param name="signIn">The sign-in. Its device must be stored.</param>
    /// <param name="firstToken">Its first refresh token.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when both are stored.</returns>
    Task AddAsync(SignIn signIn, RefreshToken firstToken, CancellationToken cancellationToken = default);

    /// <summary>Finds a refresh token by its hash, with its sign-in.</summary>
    /// <param name="tokenHash">The hash of the token a client sent.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The token and its sign-in, or <c>null</c> when no token has this hash.</returns>
    Task<(RefreshToken Token, SignIn SignIn)?> FindAsync(byte[] tokenHash, CancellationToken cancellationToken = default);

    /// <summary>
    /// Exchanges a token for its successor: marks it rotated and stores the successor, only if the token has not been
    /// rotated or revoked yet. Also records the use on the sign-in.
    /// </summary>
    /// <param name="tokenId">The token that is shown.</param>
    /// <param name="successor">The new token, of the same sign-in.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when this call rotated the token; <c>false</c> when it had been rotated or revoked meanwhile.</returns>
    Task<bool> RotateAsync(Guid tokenId, RefreshToken successor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives a token that was rotated a moment ago a fresh successor (the grace window): stores the new one and points the
    /// token at it. Only for a token that is not revoked. The earlier successor stays valid: the client may have received
    /// it (two requests with the same token at once), and withdrawing it would sign that client out.
    /// </summary>
    /// <param name="tokenId">The rotated token that is shown again.</param>
    /// <param name="successor">The new token, of the same sign-in.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the successor was stored; <c>false</c> when the token was revoked meanwhile.</returns>
    Task<bool> ReissueAsync(Guid tokenId, RefreshToken successor, CancellationToken cancellationToken = default);

    /// <summary>Ends a sign-in and every one of its refresh tokens.</summary>
    /// <param name="signInId">The sign-in.</param>
    /// <param name="revokedAt">When it ended.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when it was active until now; <c>false</c> when it did not exist or had already ended.</returns>
    Task<bool> RevokeAsync(Guid signInId, DateTimeOffset revokedAt, CancellationToken cancellationToken = default);

    /// <summary>Gets a sign-in.</summary>
    /// <param name="signInId">The sign-in.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The sign-in, or <c>null</c>.</returns>
    Task<SignIn?> GetAsync(Guid signInId, CancellationToken cancellationToken = default);

    /// <summary>Records the profile a sign-in's device has chosen, so that refreshes keep it.</summary>
    /// <param name="signInId">The sign-in.</param>
    /// <param name="profileId">The profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the sign-in is active and was changed.</returns>
    Task<bool> SetProfileAsync(Guid signInId, Guid profileId, CancellationToken cancellationToken = default);

    /// <summary>Ends every active sign-in of an account, except one, with all their refresh tokens.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="exceptSignInId">A sign-in to keep (the caller's own), or <c>null</c> to end them all.</param>
    /// <param name="revokedAt">When they ended.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The sign-ins that were active until now.</returns>
    Task<IReadOnlyList<Guid>> RevokeAllAsync(Guid accountId, Guid? exceptSignInId, DateTimeOffset revokedAt, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes a profile away from the active sign-ins on it (SEC-R4, M1): a native sign-in forgets its choice, so its device
    /// chooses a profile again; a compatible sign-in, which cannot choose, ends with all its tokens.
    /// </summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="revokedAt">When the compatible sign-ins ended.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The sign-ins that were on the profile, of both kinds.</returns>
    Task<IReadOnlyList<Guid>> DetachProfileAsync(Guid profileId, DateTimeOffset revokedAt, CancellationToken cancellationToken = default);

    /// <summary>Records a use of a compatible sign-in and moves its end (and its token's) to the new time.</summary>
    /// <param name="signInId">The sign-in.</param>
    /// <param name="usedAt">When it was used.</param>
    /// <param name="expiresAt">Its new end.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the change is stored.</returns>
    Task ExtendAsync(Guid signInId, DateTimeOffset usedAt, DateTimeOffset expiresAt, CancellationToken cancellationToken = default);
}
