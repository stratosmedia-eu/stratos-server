// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth.SignIns.Commands;

/// <summary>Turns "start in this profile" off for a device (GAPS #126): its start token stops working. No PIN needed.</summary>
/// <param name="tokens">Removes the token.</param>
public sealed class ClearStartProfileTokenHandler(IStartProfileTokenStore tokens)
{
    /// <summary>Removes the start token of the caller's sign-in, when it has one.</summary>
    /// <param name="signInId">The caller's sign-in.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the token is gone.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task HandleAsync(Guid signInId, CancellationToken cancellationToken = default) =>
        tokens.DeleteAsync(signInId, cancellationToken);
}
