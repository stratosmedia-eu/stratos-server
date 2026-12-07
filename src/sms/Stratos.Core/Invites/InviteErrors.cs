// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Invites;

/// <summary>The errors of invites (PROF-01). Codes start with <c>invite.</c>.</summary>
public static class InviteErrors
{
    /// <summary>The longest note on an invite.</summary>
    public const int MaxNoteLength = 200;

    /// <summary>
    /// Gets the one answer for a code that does not work: unknown, already used, expired, or revoked. The same answer
    /// for all of them, so a guesser learns nothing about which codes exist.
    /// </summary>
    public static Error Invalid { get; } = Error.NotFound(
        "invite.invalid",
        "This invite code does not work. It may have expired or been used already; ask for a new one.");

    /// <summary>Gets the error for an expiry outside 1 hour to 30 days.</summary>
    public static Error ExpiryInvalid { get; } = Error.Validation(
        "invite.expiryInvalid",
        "An invite works for 1 hour to 30 days (720 hours).");

    /// <summary>Gets the error for a household invite that also names libraries: a household sees every library.</summary>
    public static Error LibrariesForHousehold { get; } = Error.Validation(
        "invite.librariesForHousehold",
        "A household invite gets every library; leave the library list empty, or make a guest invite.");

    /// <summary>Gets the error for a note that is empty, too long, or has control characters.</summary>
    public static Error NoteInvalid { get; } = Error.Validation(
        "invite.noteInvalid",
        "The note has 1 to 200 characters and no control characters.");

    /// <summary>Gets the error for an invite the admin asked for by an identifier that does not exist.</summary>
    /// <param name="inviteId">The identifier.</param>
    /// <returns>A <see cref="ErrorKind.NotFound"/> error.</returns>
    public static Error NotFound(Guid inviteId) => Error.NotFound(
        "invite.notFound",
        $"No invite exists with ID '{inviteId}'.");

    /// <summary>Gets the error for revoking an invite that was already used.</summary>
    public static Error AlreadyRedeemed { get; } = Error.Conflict(
        "invite.alreadyRedeemed",
        "This invite was used already; change or delete the account it created instead.");
}
