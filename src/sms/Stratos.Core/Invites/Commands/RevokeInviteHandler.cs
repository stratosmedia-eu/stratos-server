// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk.Invites;

namespace Stratos.Core.Invites.Commands;

/// <summary>Withdraws an invite for the server admin (PROF-01). The row stays, marked revoked, as the audit record.</summary>
/// <param name="invites">Finds and marks the invite.</param>
/// <param name="time">The clock.</param>
public sealed class RevokeInviteHandler(IInviteStore invites, TimeProvider time)
{
    /// <summary>Withdraws the invite. An invite that is already revoked or expired stays as it is (success).</summary>
    /// <param name="inviteId">The invite.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, <see cref="InviteErrors.NotFound"/>, or <see cref="InviteErrors.AlreadyRedeemed"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid inviteId, CancellationToken cancellationToken = default)
    {
        if (await invites.GetByIdAsync(inviteId, cancellationToken).ConfigureAwait(false) is not { } invite)
        {
            return InviteErrors.NotFound(inviteId);
        }

        var now = time.GetUtcNow();
        if (invite.StatusAt(now) == InviteStatus.Redeemed)
        {
            return InviteErrors.AlreadyRedeemed;
        }

        // False only when it was revoked already, or redeemed a moment ago: report that one.
        if (!await invites.RevokeAsync(inviteId, now, cancellationToken).ConfigureAwait(false)
            && (await invites.GetByIdAsync(inviteId, cancellationToken).ConfigureAwait(false))?.RedeemedAt is not null)
        {
            return InviteErrors.AlreadyRedeemed;
        }

        return Result.Success();
    }
}
