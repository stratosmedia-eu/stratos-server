// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Sdk.RatingGroups;

namespace Stratos.Core.RatingGroups.Commands;

/// <summary>Creates, changes, and removes the rating groups of the caller's own account (DECISIONS.md D-13).</summary>
/// <param name="groups">Keeps the groups.</param>
/// <param name="libraries">Checks that the blocked libraries exist.</param>
/// <param name="time">The clock.</param>
/// <param name="events">Publishes <see cref="AccountAccessChanged"/>, so the account's open hub connections end (GAPS #66).</param>
public sealed class SaveRatingGroupHandler(IRatingGroupStore groups, ILibraryRepository libraries, TimeProvider time, IEventPublisher events)
{
    /// <summary>Creates a group in the account.</summary>
    /// <param name="accountId">The caller's account.</param>
    /// <param name="request">The group's values.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The new group, or a validation error of <see cref="RatingGroupErrors"/>, or <see cref="LibraryErrors.NotFound"/> for a
    /// blocked library that does not exist.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<RatingGroup>> CreateAsync(Guid accountId, RatingGroupRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var group = RatingGroup.Create(Guid.CreateVersion7(), accountId, request.Name, request.MaxMinAge, request.UnratedPolicy, request.BlockedLibraryIds?.ToArray(), time.GetUtcNow());
        if (group.IsFailure)
        {
            return group.Error;
        }

        if (await FindMissingLibraryAsync(group.Value, cancellationToken).ConfigureAwait(false) is { } missing)
        {
            return LibraryErrors.NotFound(missing);
        }

        await groups.AddAsync(group.Value, cancellationToken).ConfigureAwait(false);
        return group;
    }

    /// <summary>Replaces the values of a group of the account.</summary>
    /// <param name="accountId">The caller's account.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="request">The group's new values.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The group as stored, or <see cref="RatingGroupErrors.NotFound"/> (also for a group of another account), a validation
    /// error of <see cref="RatingGroupErrors"/>, or <see cref="LibraryErrors.NotFound"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<RatingGroup>> UpdateAsync(Guid accountId, Guid groupId, RatingGroupRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (await groups.GetAsync(accountId, groupId, cancellationToken).ConfigureAwait(false) is not { } existing)
        {
            return RatingGroupErrors.NotFound(groupId);
        }

        var group = RatingGroup.Create(existing.Id, accountId, request.Name, request.MaxMinAge, request.UnratedPolicy, request.BlockedLibraryIds?.ToArray(), existing.CreatedAt, time.GetUtcNow(), existing.ProfileIds.ToArray());
        if (group.IsFailure)
        {
            return group.Error;
        }

        if (await FindMissingLibraryAsync(group.Value, cancellationToken).ConfigureAwait(false) is { } missing)
        {
            return LibraryErrors.NotFound(missing);
        }

        if (!await groups.UpdateAsync(group.Value, cancellationToken).ConfigureAwait(false))
        {
            return RatingGroupErrors.NotFound(groupId);
        }

        await events.PublishAsync(new AccountAccessChanged(accountId, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        return group;
    }

    /// <summary>Removes a group; its profiles become unrestricted.</summary>
    /// <param name="accountId">The caller's account.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="RatingGroupErrors.NotFound"/> (also for a group of another account).</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> DeleteAsync(Guid accountId, Guid groupId, CancellationToken cancellationToken = default)
    {
        if (!await groups.DeleteAsync(accountId, groupId, cancellationToken).ConfigureAwait(false))
        {
            return RatingGroupErrors.NotFound(groupId);
        }

        await events.PublishAsync(new AccountAccessChanged(accountId, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    private async Task<Guid?> FindMissingLibraryAsync(RatingGroup group, CancellationToken cancellationToken)
    {
        foreach (var libraryId in group.BlockedLibraryIds)
        {
            if (await libraries.GetByIdAsync(libraryId, cancellationToken).ConfigureAwait(false) is null)
            {
                return libraryId;
            }
        }

        return null;
    }
}
