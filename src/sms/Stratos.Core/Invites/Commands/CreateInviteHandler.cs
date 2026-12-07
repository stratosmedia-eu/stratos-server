// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Ids;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Sdk.Invites;

namespace Stratos.Core.Invites.Commands;

/// <summary>Makes an invite for the server admin (PROF-01).</summary>
/// <param name="invites">Stores the invite.</param>
/// <param name="libraries">Checks that the chosen libraries exist.</param>
/// <param name="ids">Creates the identifier.</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// A household invite gives every library and, unless a limit is named, no stream limit; a guest invite gives the
/// chosen libraries and the server's default stream limit (DECISIONS.md D-16), like <see cref="Accounts.Commands.CreateAccountHandler"/>.
/// </remarks>
public sealed class CreateInviteHandler(IInviteStore invites, ILibraryRepository libraries, IIdGenerator ids, TimeProvider time)
{
    /// <summary>Makes the invite.</summary>
    /// <param name="request">What the invite grants.</param>
    /// <param name="createdBy">The server admin's account.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The stored invite and its code (shown once), or <see cref="InviteErrors.ExpiryInvalid"/>,
    /// <see cref="InviteErrors.LibrariesForHousehold"/>, <see cref="InviteErrors.NoteInvalid"/>,
    /// <see cref="AccountErrors.MaxConcurrentStreamsInvalid"/>, or <see cref="LibraryErrors.NotFound"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<(Invite Invite, string Code)>> HandleAsync(CreateInviteRequest request, Guid createdBy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var lifetime = request.ExpiresInHours is { } hours ? TimeSpan.FromHours(hours) : Invite.DefaultLifetime;
        if (lifetime < Invite.MinLifetime || lifetime > Invite.MaxLifetime)
        {
            return InviteErrors.ExpiryInvalid;
        }

        Guid[] chosen = [.. (request.LibraryIds ?? []).Distinct()];
        if (request.IsHousehold && chosen.Length > 0)
        {
            return InviteErrors.LibrariesForHousehold;
        }

        var streams = request.MaxConcurrentStreams
            ?? (request.IsHousehold ? Account.UnlimitedStreams : Account.DefaultMaxConcurrentStreams);
        if (streams is < Account.UnlimitedStreams or > Account.MaxConcurrentStreamsLimit)
        {
            return AccountErrors.MaxConcurrentStreamsInvalid;
        }

        string? note = null;
        if (request.Note is not null && (note = DomainRules.NormalizeText(request.Note, InviteErrors.MaxNoteLength)) is null)
        {
            return InviteErrors.NoteInvalid;
        }

        foreach (var libraryId in chosen)
        {
            if (await libraries.GetByIdAsync(libraryId, cancellationToken).ConfigureAwait(false) is null)
            {
                return LibraryErrors.NotFound(libraryId);
            }
        }

        var now = time.GetUtcNow();
        var (code, hash) = InviteCode.New();
        var invite = new Invite(
            ids.NewId(), hash, request.IsHousehold, request.IsHousehold, chosen, streams, request.AllowsRemoteSignIn, note, createdBy, now, now + lifetime);
        await invites.AddAsync(invite, cancellationToken).ConfigureAwait(false);
        return (invite, code);
    }
}
