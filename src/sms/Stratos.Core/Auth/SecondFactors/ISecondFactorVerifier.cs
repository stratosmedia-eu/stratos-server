// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth.SecondFactors;

/// <summary>Checks an account's second factor (DECISIONS.md D-34) where a use case needs it, such as approving a TV (AUTH-07).</summary>
public interface ISecondFactorVerifier
{
    /// <summary>Tells whether the account has a second factor that must be checked.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the account has one.</returns>
    Task<bool> HasFactorAsync(Guid accountId, CancellationToken cancellationToken = default);

    /// <summary>Checks a code of the account's authenticator app; a code that matched once never matches again.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="code">The code as the person typed it.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the code is right and was not used before.</returns>
    Task<bool> VerifyAsync(Guid accountId, string code, CancellationToken cancellationToken = default);
}
