// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Streaming;

/// <summary>
/// Issues and checks stream tokens (STR-01.2): short-lived permissions in the query of a stream URL, because players
/// (AVPlay, ExoPlayer) cannot always send a header. A stream token is not an access token, and neither opens what the
/// other does.
/// </summary>
/// <remarks>
/// Tokens are signed with the server's Ed25519 key, so a future storage node can check them offline with only the
/// server's public key (ROADMAP NODE). They are scoped to item, profile and device, and tied to the sign-in they were
/// issued for: when that sign-in ends, every token issued for it is refused.
/// </remarks>
public interface IStreamTokens
{
    /// <summary>Issues a token for one item, valid for <see cref="StreamTokenLifetime.For(long?)"/> of its duration.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="profileId">The profile that is watching. The caller has checked that it may see the item.</param>
    /// <param name="signInId">The sign-in of the caller's access token; it names the device.</param>
    /// <param name="durationMs">The duration of the item in milliseconds, or <see langword="null"/> when unknown.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The token, or <see cref="Auth.AuthErrors.InvalidToken"/> when the sign-in no longer exists or has ended.</returns>
    Task<Result<IssuedStreamToken>> IssueAsync(Guid itemId, Guid profileId, Guid signInId, long? durationMs, CancellationToken cancellationToken = default);

    /// <summary>Checks a token for a request to one item.</summary>
    /// <param name="token">The token from the query.</param>
    /// <param name="itemId">The item the request is for.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// What the token allows. Otherwise <see cref="Auth.AuthErrors.TokenExpired"/> for an expired token, and
    /// <see cref="Auth.AuthErrors.InvalidToken"/> for anything else: malformed, not signed by this server, for another
    /// item, or of a sign-in that has ended. The visibility of the item is not checked here.
    /// </returns>
    Task<Result<StreamGrant>> ValidateAsync(string token, Guid itemId, CancellationToken cancellationToken = default);
}
