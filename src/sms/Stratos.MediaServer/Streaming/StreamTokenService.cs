// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Results;
using Stratos.Core.Streaming;
using Stratos.MediaServer.Identity;

namespace Stratos.MediaServer.Streaming;

/// <summary>Issues and checks stream tokens with the server's Ed25519 key (STR-01.2, <see cref="StreamTokenFormat"/>).</summary>
/// <param name="identity">The server key.</param>
/// <param name="signIns">The sign-ins, read on every check so that an ended sign-in is refused even after a restart.</param>
/// <param name="revoked">The sign-ins that ended in the last minutes (checked first, without the database).</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// A check reads the sign-in by its primary key, once per request. Players send a request when they open the stream and on
/// every seek, not per segment, so that is cheap; it is what makes revocation work for a token that lives up to 12 hours.
/// A token works only while its sign-in is on the token's profile.
/// </remarks>
internal sealed class StreamTokenService(IServerIdentity identity, ISignInStore signIns, RevokedSignIns revoked, TimeProvider time) : IStreamTokens
{
    /// <inheritdoc/>
    public async Task<Result<IssuedStreamToken>> IssueAsync(Guid itemId, Guid profileId, Guid signInId, long? durationMs, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        if (await FindActiveAsync(signInId, now, cancellationToken) is not { } signIn || signIn.ProfileId != profileId)
        {
            return AuthErrors.InvalidToken;
        }

        var expiresAt = DateTimeOffset.FromUnixTimeSeconds((now + StreamTokenLifetime.For(durationMs)).ToUnixTimeSeconds());
        var grant = new StreamGrant(itemId, profileId, signIn.DeviceId, signInId, expiresAt);
        return new IssuedStreamToken(StreamTokenFormat.Write(grant, data => identity.Sign(data)), expiresAt);
    }

    /// <inheritdoc/>
    public async Task<Result<StreamGrant>> ValidateAsync(string token, Guid itemId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(token);
        var grant = StreamTokenFormat.Read(token, (data, signature) => identity.Verify(data, signature));
        if (grant is null || grant.ItemId != itemId)
        {
            return AuthErrors.InvalidToken;
        }

        var now = time.GetUtcNow();
        if (now >= grant.ExpiresAt)
        {
            return AuthErrors.TokenExpired;
        }

        var signIn = await FindActiveAsync(grant.SignInId, now, cancellationToken);
        // Also refused once the sign-in left the token's profile (a new PIN, a deleted or demoted profile, SEC-R4 M1).
        return signIn is not null && signIn.DeviceId == grant.DeviceId && signIn.ProfileId == grant.ProfileId ? grant : AuthErrors.InvalidToken;
    }

    private async Task<SignIn?> FindActiveAsync(Guid signInId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (revoked.Contains(signInId))
        {
            return null;
        }

        var signIn = await signIns.GetAsync(signInId, cancellationToken);
        return signIn is { RevokedAt: null } && signIn.ExpiresAt > now ? signIn : null;
    }
}
