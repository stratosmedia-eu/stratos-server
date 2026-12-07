// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Core.Accounts;
using Stratos.Core.Ids;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Libraries.Commands;

/// <summary>Creates a library for a server admin and hands it to the domain plugin of its media type.</summary>
/// <param name="libraries">Stores the library.</param>
/// <param name="providers">Finds the enabled domain plugin of the media type.</param>
/// <param name="ids">Creates the identifiers.</param>
/// <param name="time">The clock.</param>
/// <param name="accounts">Checks the owning account of a home-video library.</param>
/// <param name="events">Announces that the library exists.</param>
/// <param name="credentials">Stores the logons of network shares and deletes them with their roots.</param>
public sealed class CreateLibraryHandler(ILibraryRepository libraries, IDomainProviderCatalog providers, IIdGenerator ids, TimeProvider time, IAccountRepository accounts, IEventPublisher events, IStorageCredentialStore credentials)
{
    /// <summary>Creates the library, with no caller account (a home-video library then needs its owner in the request).</summary>
    /// <param name="request">The name, the media type, and the roots.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>As <see cref="HandleAsync(CreateLibraryRequest, Guid?, CancellationToken)"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<Result<Guid>> HandleAsync(CreateLibraryRequest request, CancellationToken cancellationToken = default) =>
        HandleAsync(request, callerAccountId: null, cancellationToken);

    /// <summary>Creates the library.</summary>
    /// <param name="request">The name, the media type, and the roots.</param>
    /// <param name="callerAccountId">
    /// The account of the server admin who creates it: the owner of a home-video library when the request names none.
    /// </param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The identifier of the new library, or <see cref="LibraryErrors.MediaTypeUnavailable"/> when no enabled plugin
    /// handles the media type, or any error of <see cref="Library.Create"/> (among them <see cref="LibraryErrors.ContentInvalid"/>) and <see cref="LibraryRoot.Create"/>, or
    /// <see cref="LibraryErrors.NameTaken"/>, or <see cref="LibraryErrors.RootPrivate"/>; for home videos <see cref="LibraryErrors.OwnerInvalid"/> or
    /// <see cref="LibraryErrors.ShareAccountNotFound"/> when the owning account does not exist.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<Guid>> HandleAsync(CreateLibraryRequest request, Guid? callerAccountId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Logons are stored while the roots are built; a command that fails after that deletes them again.
        var logons = new RootLogons(credentials);
        try
        {
            return await CreateAsync(request, callerAccountId, logons, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (!logons.IsSaved)
            {
                await logons.RollBackAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private async Task<Result<Guid>> CreateAsync(CreateLibraryRequest request, Guid? callerAccountId, RootLogons logons, CancellationToken cancellationToken)
    {

        if (!Enum.IsDefined(request.MediaType))
        {
            return LibraryErrors.MediaTypeInvalid;
        }

        var roots = new List<LibraryRoot>();
        foreach (var dto in request.Roots ?? [])
        {
            var root = LibraryRoot.Create(ids.NewId(), dto.Kind, dto.Location);
            if (root.IsFailure)
            {
                return root.Error;
            }

            var withLogon = await logons.ApplyAsync(dto, root.Value, existing: null, cancellationToken).ConfigureAwait(false);
            if (withLogon.IsFailure)
            {
                return withLogon.Error;
            }

            roots.Add(withLogon.Value);
        }

        var pluginId = providers.FindProviderId(request.MediaType);
        if (pluginId is null)
        {
            return LibraryErrors.MediaTypeUnavailable(request.MediaType);
        }

        // A home-video library belongs to the account the request names, else to the creating admin's; no other library
        // has an owner (Library.Create refuses one).
        var owner = request.Content == LibraryContent.HomeVideos ? request.OwnerAccountId ?? callerAccountId : request.OwnerAccountId;
        if (request.Content == LibraryContent.HomeVideos && owner is { } ownerId && await accounts.GetByIdAsync(ownerId, cancellationToken).ConfigureAwait(false) is null)
        {
            return LibraryErrors.ShareAccountNotFound;
        }

        var library = Library.Create(ids.NewId(), request.Name, request.MediaType, roots, pluginId, time.GetUtcNow(), content: request.Content, ownerAccountId: owner);
        if (library.IsFailure)
        {
            return library.Error;
        }

        if (library.Value.CheckPrivateRoots(await libraries.ListAsync(cancellationToken).ConfigureAwait(false)) is { } taken)
        {
            return taken;
        }

        var stored = await libraries.AddAsync(library.Value, cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure)
        {
            return stored.Error;
        }

        logons.MarkSaved();
        await events.PublishAsync(new LibraryChanged(library.Value.Id, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        return library.Value.Id;
    }
}
