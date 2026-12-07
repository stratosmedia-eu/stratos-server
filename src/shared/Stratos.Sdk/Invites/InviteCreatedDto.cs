// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Invites;

/// <summary>
/// Answer to <c>POST /api/v1/invites</c>: the only time the code is shown. The server keeps a hash of it, so a lost code
/// cannot be shown again; make a new invite instead.
/// </summary>
/// <param name="Invite">The invite as it appears in the list.</param>
/// <param name="Code">The short code to type, such as <c>K7QM-3XPA-RW9D</c> (letters and digits, dashes optional).</param>
/// <param name="Link">
/// The invite link, with the code after <c>#</c> so that it never reaches a server log or a proxy, for example
/// <c>https://media.example.org/invite#K7QM-3XPA-RW9D</c>. It is also the payload for a QR code.
/// </param>
public sealed record InviteCreatedDto(InviteDto Invite, string Code, string Link)
{
    /// <summary>Returns a text form without the code.</summary>
    /// <returns>The record's members, with the code and link replaced by a placeholder.</returns>
    public override string ToString() => $"{nameof(InviteCreatedDto)} {{ {nameof(Invite)} = {Invite}, {nameof(Code)} = ***, {nameof(Link)} = *** }}";
}
