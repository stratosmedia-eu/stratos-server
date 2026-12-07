// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Invites;

namespace Stratos.Core.Database.Rows;

/// <summary>A row of <c>invites</c> (PROF-01). See <see cref="LibraryRow"/> for why rows are shared.</summary>
public sealed class InviteRow
{
    /// <summary>The columns in the order of the insert, for both providers.</summary>
    public const string Columns =
        "id, code_hash, is_household, all_libraries, max_concurrent_streams, allows_remote_sign_in, note, created_by, created_at, expires_at, redeemed_at, redeemed_account_id, revoked_at";

    /// <summary>The parameters matching <see cref="Columns"/>.</summary>
    public const string Parameters =
        "@Id, @CodeHash, @IsHousehold, @AllLibraries, @MaxConcurrentStreams, @AllowsRemoteSignIn, @Note, @CreatedBy, @CreatedAt, @ExpiresAt, @RedeemedAt, @RedeemedAccountId, @RevokedAt";

    /// <summary>Gets or sets the identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the hash of the code.</summary>
    public required byte[] CodeHash { get; set; }

    /// <summary>Gets or sets a value indicating whether the new account is a household account.</summary>
    public bool IsHousehold { get; set; }

    /// <summary>Gets or sets a value indicating whether the new account sees every library.</summary>
    public bool AllLibraries { get; set; }

    /// <summary>Gets or sets the new account's stream limit.</summary>
    public int MaxConcurrentStreams { get; set; }

    /// <summary>Gets or sets a value indicating whether the new account may sign in from outside when that is limited.</summary>
    public bool AllowsRemoteSignIn { get; set; }

    /// <summary>Gets or sets the admin's note.</summary>
    public string? Note { get; set; }

    /// <summary>Gets or sets the account that made the invite.</summary>
    public Guid? CreatedBy { get; set; }

    /// <summary>Gets or sets when the invite was made.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets when it stops working.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Gets or sets when it was redeemed.</summary>
    public DateTimeOffset? RedeemedAt { get; set; }

    /// <summary>Gets or sets the account it created.</summary>
    public Guid? RedeemedAccountId { get; set; }

    /// <summary>Gets or sets when it was withdrawn.</summary>
    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>Describes an invite for a write statement.</summary>
    /// <param name="invite">The invite.</param>
    /// <returns>The row.</returns>
    public static InviteRow From(Invite invite)
    {
        ArgumentNullException.ThrowIfNull(invite);
        return new()
        {
            Id = invite.Id,
            CodeHash = invite.CodeHash,
            IsHousehold = invite.IsHousehold,
            AllLibraries = invite.HasAllLibraries,
            MaxConcurrentStreams = invite.MaxConcurrentStreams,
            AllowsRemoteSignIn = invite.AllowsRemoteSignIn,
            Note = invite.Note,
            CreatedBy = invite.CreatedBy,
            CreatedAt = invite.CreatedAt,
            ExpiresAt = invite.ExpiresAt,
            RedeemedAt = invite.RedeemedAt,
            RedeemedAccountId = invite.RedeemedAccountId,
            RevokedAt = invite.RevokedAt,
        };
    }

    /// <summary>Rebuilds the invite.</summary>
    /// <param name="libraryIds">The rows of <c>invite_libraries</c> for it.</param>
    /// <returns>The invite.</returns>
    public Invite ToEntity(IEnumerable<Guid> libraryIds)
    {
        ArgumentNullException.ThrowIfNull(libraryIds);
        return new(
            Id, CodeHash, IsHousehold, AllLibraries, [.. libraryIds.Order()], MaxConcurrentStreams, AllowsRemoteSignIn, Note, CreatedBy,
            CreatedAt, ExpiresAt, RedeemedAt, RedeemedAccountId, RevokedAt);
    }
}
