// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.People.Queries;

/// <summary>Lists a person's filmography for the profile (VID-08.2c): only credits in items the profile may see (the visibility filter, D-13).</summary>
/// <param name="store">Reads the credits.</param>
public sealed class PersonCreditsHandler(IPersonStore store)
{
    /// <summary>Lists one page of a person's credits.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="personId">The person.</param>
    /// <param name="offset">How many to skip.</param>
    /// <param name="limit">How many at most.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The page and the total, or <see cref="PersonErrors.NotFound(Guid)"/> when the person has no visible credit.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<(IReadOnlyList<PersonCredit> Items, int Total)>> ListAsync(Guid profileId, Guid personId, int offset, int limit, CancellationToken cancellationToken = default)
    {
        if (!await store.HasVisibleCreditAsync(personId, profileId, cancellationToken).ConfigureAwait(false))
        {
            return PersonErrors.NotFound(personId);
        }

        return await store.ListCreditsAsync(personId, profileId, offset, limit, cancellationToken).ConfigureAwait(false);
    }
}
