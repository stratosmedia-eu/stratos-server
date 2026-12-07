// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Accounts;

/// <summary>Recovery codes that let an account holder back in after losing the password or second factor (SEAMS-01, D-34).</summary>
/// <remarks>A seam without an implementation yet: the two-factor card may still change its shape.</remarks>
public interface IAccountRecovery
{
    /// <summary>Issues a new set of single-use recovery codes and voids the earlier set.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The codes, shown once and stored only as hashes, or an error when the account does not exist.</returns>
    Task<Result<IReadOnlyList<string>>> IssueCodesAsync(Guid accountId, CancellationToken cancellationToken = default);

    /// <summary>Uses up one recovery code.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="code">The code the person typed.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success when the code was valid and unused; an error otherwise.</returns>
    Task<Result> RedeemCodeAsync(Guid accountId, string code, CancellationToken cancellationToken = default);
}
