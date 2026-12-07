// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Libraries.Commands;

/// <summary>Renames a library and replaces its roots, for a server admin.</summary>
/// <param name="libraries">Loads and stores the library.</param>
/// <param name="providers">The storage providers, one per kind of root.</param>
/// <param name="ids">Creates the identifiers of new roots.</param>
/// <param name="time">The clock.</param>
/// <param name="events">Announces that the library changed.</param>
/// <param name="credentials">Stores the logons of network shares and deletes them with their roots.</param>
/// <param name="resolver">Turns a root into a storage root with its logon.</param>
/// <remarks>
/// <para>
/// A requested root with the same kind and location as an existing root is that root and keeps its identifier (and so its
/// items). Every other requested root is new. An existing root that is not requested is removed, and removing it deletes
/// its items with their watch history (LIB-01.1). Two checks guard that: a root that is offline is never removed
/// (D-11: unreachable is not empty), and removing a root that holds items needs <c>ConfirmItemRemoval</c>.
/// </para>
/// <para>A requested root may carry a <c>Logon</c> (stored encrypted, replacing the old one), or <c>RemoveLogon</c>; with neither it keeps its stored logon. A logon is deleted with its root, and with the library.</para>
/// <para>The media type and the plugin of the library do not change. The content (films, series, home videos) changes when the request names it.</para>
/// </remarks>
public sealed class UpdateLibraryHandler(ILibraryRepository libraries, IEnumerable<IStorageProvider> providers, IIdGenerator ids, TimeProvider time, IEventPublisher events, IStorageCredentialStore credentials, IStorageRootResolver resolver)
{
    private static readonly SemaphoreSlim UpdateLock = new(1, 1);

    /// <summary>Changes the library.</summary>
    /// <param name="id">The identifier of the library.</param>
    /// <param name="request">The new name, the new roots, and whether the removal of items is confirmed.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success, or <see cref="LibraryErrors.NotFound"/>, an error of <see cref="Library.Create"/> or
    /// <see cref="LibraryRoot.Create"/>, <see cref="LibraryErrors.NameTaken"/>, <see cref="LibraryErrors.RootOffline"/>,
    /// <see cref="LibraryErrors.RootPrivate"/>, or <see cref="LibraryErrors.RootRemovalUnconfirmed"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid id, UpdateLibraryRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // One update at a time: the command reads the library, stores and discards logons, and writes the roots back, so two at
        // once could write back an old credentials_ref (an orphaned secret, or a root that points at a deleted one). Updates
        // are rare admin actions and the server is one process, so one lock is the simplest safe check, the same on both providers.
        await UpdateLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await HandleLockedAsync(id, request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            UpdateLock.Release();
        }
    }

    private async Task<Result> HandleLockedAsync(Guid id, UpdateLibraryRequest request, CancellationToken cancellationToken)
    {
        // A logon is stored while the roots are built and the ones it replaces are deleted once the change is saved; a
        // command that fails before that deletes the new ones again.
        var logons = new RootLogons(credentials);
        try
        {
            return await UpdateAsync(id, request, logons, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (logons.IsSaved)
            {
                await logons.CommitAsync(CancellationToken.None).ConfigureAwait(false);
            }
            else
            {
                await logons.RollBackAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private async Task<Result> UpdateAsync(Guid id, UpdateLibraryRequest request, RootLogons logons, CancellationToken cancellationToken)
    {

        var library = await libraries.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (library is null)
        {
            return LibraryErrors.NotFound(id);
        }

        var roots = new List<LibraryRoot>();
        foreach (var dto in request.Roots ?? [])
        {
            var root = LibraryRoot.Create(ids.NewId(), dto.Kind, dto.Location);
            if (root.IsFailure)
            {
                return root.Error;
            }

            var existing = library.Roots.FirstOrDefault(each => each.Kind == root.Value.Kind && RootLocation.AreSame(each.Kind, each.Location, root.Value.Location));
            var withLogon = await logons.ApplyAsync(dto, existing ?? root.Value, existing?.CredentialsRef, cancellationToken).ConfigureAwait(false);
            if (withLogon.IsFailure)
            {
                return withLogon.Error;
            }

            roots.Add(withLogon.Value);
        }

        // Becoming a home-video library would hide it from everyone at once, and leaving it would show private recordings
        // to every account: neither is a change of content, so both are refused (HOMEVID).
        var content = request.Content ?? library.Content;
        if ((content == LibraryContent.HomeVideos) != library.IsPrivate)
        {
            return LibraryErrors.ContentLocked;
        }

        var changed = Library.Create(library.Id, request.Name, library.MediaType, roots, library.PluginId, library.CreatedAt, time.GetUtcNow(), content, library.OwnerAccountId);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        if (changed.Value.CheckPrivateRoots(await libraries.ListAsync(cancellationToken).ConfigureAwait(false)) is { } taken)
        {
            return taken;
        }

        var kept = changed.Value.Roots.Select(root => root.Id).ToHashSet();
        var removed = library.Roots.Where(root => !kept.Contains(root.Id)).ToArray();
        if (removed.Length > 0)
        {
            foreach (var gone in removed)
            {
                logons.Discard(gone.CredentialsRef);
            }

            var check = await CheckRemovalAsync(library, removed, request.ConfirmItemRemoval, cancellationToken).ConfigureAwait(false);
            if (check.IsFailure)
            {
                return check;
            }
        }

        var updated = await libraries.UpdateAsync(changed.Value, cancellationToken).ConfigureAwait(false);
        if (updated.IsSuccess)
        {
            logons.MarkSaved();
            await events.PublishAsync(new LibraryChanged(id, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        }

        return updated;
    }

    private async Task<Result> CheckRemovalAsync(Library library, LibraryRoot[] removed, bool confirmed, CancellationToken cancellationToken)
    {
        foreach (var root in removed)
        {
            var provider = providers.FirstOrDefault(each => each.Kind == root.Kind)
                ?? throw new InvalidOperationException($"No storage provider is registered for roots of kind '{root.Kind}'.");
            var listing = await provider.ListAsync(await resolver.ResolveAsync(root, cancellationToken).ConfigureAwait(false), StoragePath.Root, cancellationToken).ConfigureAwait(false);
            if (listing.IsFailure && StorageErrors.IsOffline(listing.Error))
            {
                return LibraryErrors.RootOffline(root.Location);
            }
        }

        var items = await libraries.CountItemsInRootsAsync(library.Id, [.. removed.Select(root => root.Id)], cancellationToken).ConfigureAwait(false);
        return items > 0 && !confirmed ? LibraryErrors.RootRemovalUnconfirmed(items) : Result.Success();
    }
}
