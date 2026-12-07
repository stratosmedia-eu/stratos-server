// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Invites;

/// <summary>
/// A new invite, made by the server admin. Body of <c>POST /api/v1/invites</c>. What it grants is read when the invite is
/// redeemed and becomes the new account's settings, which the admin can change afterwards (DECISIONS.md D-16).
/// </summary>
/// <param name="IsHousehold">
/// Whether the new account is a household account (family): it sees every library and starts without a stream limit.
/// Otherwise a guest account that sees only <paramref name="LibraryIds"/>.
/// </param>
/// <param name="LibraryIds">The libraries a guest account may see; must be omitted or empty for a household invite.</param>
/// <param name="MaxConcurrentStreams">
/// How many streams the new account may play at once; 0 means no limit. Omitted: no limit for a household, the
/// server's default for a guest.
/// </param>
/// <param name="AllowsRemoteSignIn">
/// Whether the new account may sign in from outside the home network when the server limits remote sign-in to selected
/// accounts. Default <c>true</c>: an invited friend usually lives elsewhere.
/// </param>
/// <param name="ExpiresInHours">How long the invite works, 1 to 720 hours (30 days); omitted: 168 hours (7 days).</param>
/// <param name="Note">A note for the admin's own list, such as who the invite is for; at most 200 characters.</param>
public sealed record CreateInviteRequest(
    bool IsHousehold = false,
    IReadOnlyList<Guid>? LibraryIds = null,
    int? MaxConcurrentStreams = null,
    bool AllowsRemoteSignIn = true,
    int? ExpiresInHours = null,
    string? Note = null);
