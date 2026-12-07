// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Apps;

namespace Stratos.Core.Apps;

/// <summary>The read side of the Apps section (APPS-01): the installed apps an account may use.</summary>
public interface IAppQueries
{
    /// <summary>Lists the installed apps the account may use: those open to every account and those given to it.</summary>
    /// <param name="accountId">The account asking.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The apps, those of the official store first, then by name; each with the store it came from.</returns>
    Task<IReadOnlyList<AppDto>> ListForAccountAsync(Guid accountId, CancellationToken cancellationToken = default);
}
