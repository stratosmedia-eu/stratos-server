// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.People.Queries;

/// <summary>
/// Gets a person's record for the person page (VID-08.2c). A person with no credit in an item the profile may see is a 404. The record is
/// fetched from the metadata source once, and again only when it is more than six months old (a failed fetch is tried again on
/// the next call).
/// </summary>
/// <param name="store">Reads and stores the record.</param>
/// <param name="sources">The metadata sources of person records; the first one is asked.</param>
/// <param name="time">The clock.</param>
public sealed class PersonDetailHandler(IPersonStore store, IEnumerable<IPersonRecordSource> sources, TimeProvider time)
{
    /// <summary>The age after which a fetched record is fetched again.</summary>
    public static readonly TimeSpan RefreshAge = TimeSpan.FromDays(182);

    /// <summary>Gets the record of a person the profile may see.</summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="personId">The person.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The record, or <see cref="PersonErrors.NotFound(Guid)"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<PersonRecord>> GetAsync(Guid profileId, Guid personId, CancellationToken cancellationToken = default)
    {
        if (!await store.HasVisibleCreditAsync(personId, profileId, cancellationToken).ConfigureAwait(false)
            || await store.GetAsync(personId, cancellationToken).ConfigureAwait(false) is not { } record)
        {
            return PersonErrors.NotFound(personId);
        }

        var now = time.GetUtcNow();
        var source = sources.FirstOrDefault();
        if (record.FetchedAt is { } fetchedAt && fetchedAt.Add(RefreshAge) > now
            || source is null
            || !record.ExternalIds.ContainsKey("tmdb"))
        {
            return record;
        }

        var fetched = await source.FetchAsync(record, cancellationToken).ConfigureAwait(false);
        if (!fetched.IsSuccess)
        {
            return record;
        }

        var stored = fetched.Value with { Id = record.Id, FetchedAt = now };
        await store.SaveRecordAsync(stored, cancellationToken).ConfigureAwait(false);
        return stored;
    }
}
