// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Access;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Core.Streaming;
using Stratos.Sdk.Libraries;
using Stratos.Storage.Local;

namespace Stratos.MediaServer.Streaming;

/// <summary>
/// Opens the file of an item for direct play (STR-01): a local root gives the web server the file's path, once it passed
/// the path guard; any other root (SMB) gives the storage provider's seekable stream, never a mount on the host (D-11).
/// </summary>
internal sealed partial class DirectPlayFiles : IDirectPlayFiles
{
    private readonly IContentAccessPolicy _access;
    private readonly IMediaItemRepository _items;
    private readonly ILibraryRepository _libraries;
    private readonly ILibraryPathGuard _pathGuard;
    private readonly IStorageRootResolver _rootResolver;
    private readonly Dictionary<StorageKind, IStorageProvider> _providers;
    private readonly ILogger<DirectPlayFiles> _logger;

    /// <summary>Initializes a new instance of the <see cref="DirectPlayFiles"/> class.</summary>
    /// <param name="access">The visibility filter.</param>
    /// <param name="items">The items.</param>
    /// <param name="libraries">The libraries and their roots.</param>
    /// <param name="pathGuard">The path guard for files of this server.</param>
    /// <param name="rootResolver">Turns a root into a storage root with its logon.</param>
    /// <param name="providers">The storage providers.</param>
    /// <param name="logger">The log.</param>
    public DirectPlayFiles(
        IContentAccessPolicy access,
        IMediaItemRepository items,
        ILibraryRepository libraries,
        ILibraryPathGuard pathGuard,
        IStorageRootResolver rootResolver,
        IEnumerable<IStorageProvider> providers,
        ILogger<DirectPlayFiles> logger)
    {
        _rootResolver = rootResolver;
        _access = access;
        _items = items;
        _libraries = libraries;
        _pathGuard = pathGuard;
        _providers = providers.ToDictionary(provider => provider.Kind);
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<Result<DirectPlayFile>> OpenAsync(Guid itemId, Guid profileId, CancellationToken cancellationToken = default)
    {
        var notFound = MediaItemErrors.NotFound(itemId);

        // The visibility filter first (D-13): a hidden item costs no further work and looks like a missing one.
        if (!await _access.CanSeeItemAsync(profileId, itemId, cancellationToken))
        {
            return notFound;
        }

        if (await _items.GetByIdAsync(itemId, cancellationToken) is not { RootId: { } rootId, Path: { } path } item)
        {
            return notFound;
        }

        var root = (await _libraries.GetByIdAsync(item.LibraryId, cancellationToken))?.Roots.FirstOrDefault(each => each.Id == rootId);
        if (root is null || !_providers.TryGetValue(root.Kind, out var provider))
        {
            return notFound;
        }

        // The root is read the way the scan reads it, with its stored logon.
        var storageRoot = await _rootResolver.ResolveAsync(root, cancellationToken).ConfigureAwait(false);
        var stat = await provider.StatAsync(storageRoot, path, cancellationToken);
        if (stat.IsFailure || stat.Value.IsDirectory)
        {
            return Failed(stat.IsFailure ? stat.Error : StorageErrors.NotAFile);
        }

        var name = StoragePath.GetName(path);
        var contentType = MediaContentTypes.For(name);
        if (root.Kind == StorageKind.Local)
        {
            // The path guard (STR-01.3): the file must finally lie inside a library root, after every link is followed.
            // The file is served by the path the links lead to, as checked, not through the links again (SEC-06).
            var fullPath = await Task.Run(() => LocalStorageProvider.GetFinalPath(storageRoot, path), cancellationToken);
            if (fullPath.IsFailure)
            {
                return Failed(fullPath.Error);
            }

            if (!await _pathGuard.IsInsideLibraryAsync(fullPath.Value, cancellationToken))
            {
                LogGuardRefused(_logger, itemId);
                return notFound;
            }

            return DirectPlayFile.FromPath(name, contentType, stat.Value.Size, stat.Value.ModifiedAt, fullPath.Value);
        }

        var opened = await provider.OpenReadAsync(storageRoot, path, cancellationToken);
        return opened.IsFailure
            ? Failed(opened.Error)
            : DirectPlayFile.FromStream(name, contentType, stat.Value.ModifiedAt, opened.Value);

        Error Failed(Error error)
        {
            if (StorageErrors.IsOffline(error))
            {
                return error;
            }

            LogUnreadable(_logger, itemId, error.Code);
            return notFound;
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "The file of item {ItemId} leads outside every library root; direct play was refused.")]
    private static partial void LogGuardRefused(ILogger logger, Guid itemId);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The file of item {ItemId} cannot be read for direct play: {ErrorCode}.")]
    private static partial void LogUnreadable(ILogger logger, Guid itemId, string errorCode);
}
