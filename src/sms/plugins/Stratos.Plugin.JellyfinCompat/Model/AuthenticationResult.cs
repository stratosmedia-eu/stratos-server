// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, the server id as text, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Controller/Authentication/AuthenticationResult.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>The answer to <c>POST /Users/AuthenticateByName</c>.</summary>
/// <param name="User">The signed-in user (a Stratos profile).</param>
/// <param name="SessionInfo">The new session (a Stratos sign-in).</param>
/// <param name="AccessToken">The opaque token for the following requests. Never logged.</param>
/// <param name="ServerId">The server's id (no dashes).</param>
internal sealed record AuthenticationResult(UserDto User, SessionInfoDto SessionInfo, string AccessToken, string ServerId)
{
    /// <summary>Returns a text form without the token.</summary>
    /// <returns>The user and session, with the token replaced by a placeholder.</returns>
    public override string ToString() => $"{nameof(AuthenticationResult)} {{ User = {User.Id}, Session = {SessionInfo.Id}, {nameof(AccessToken)} = *** }}";
}
