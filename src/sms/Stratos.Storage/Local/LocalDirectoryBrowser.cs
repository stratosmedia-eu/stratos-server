// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Server;

namespace Stratos.Storage.Local;

/// <summary>The <see cref="IDirectoryBrowser"/> of this server: it reads through the local storage provider.</summary>
/// <param name="providers">The storage providers; the local one is used.</param>
public sealed class LocalDirectoryBrowser(IEnumerable<IStorageProvider> providers) : IDirectoryBrowser
{
    /// <inheritdoc/>
    public async Task<Result<DirectoryListingDto>> ListAsync(string? path, CancellationToken cancellationToken = default)
    {
        var text = path?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            if (OperatingSystem.IsWindows())
            {
                return ListDrives();
            }

            text = "/";
        }

        // The same form rules as a root, and the path must be absolute on this operating system.
        var normal = text.Length <= LibraryRoot.MaxLocationLength ? RootLocation.Normalize(StorageKind.Local, text) : null;
        if (normal is null || !Path.IsPathFullyQualified(normal))
        {
            return LibraryErrors.RootLocationInvalid(StorageKind.Local);
        }

        var anchor = Path.GetPathRoot(normal)!;
        var relative = normal[anchor.Length..].Replace(Path.DirectorySeparatorChar, StoragePath.Separator);
        if (!StoragePath.IsValid(relative))
        {
            return LibraryErrors.RootLocationInvalid(StorageKind.Local);
        }

        var provider = providers.First(each => each.Kind == StorageKind.Local);
        var listing = await provider.ListAsync(new StorageRoot(StorageKind.Local, anchor), relative, cancellationToken).ConfigureAwait(false);
        if (listing.IsFailure)
        {
            return listing.Error == StorageErrors.AccessDenied ? StorageErrors.FolderAccessDenied : listing.Error;
        }

        DirectoryEntryDto[] directories = [.. listing.Value
            .Where(entry => entry.IsDirectory)
            .Select(entry => new DirectoryEntryDto(entry.Name, Path.Join(normal, entry.Name)))
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Name, StringComparer.Ordinal)];
        var parent = relative.Length == 0 ? null : Path.GetDirectoryName(normal);
        return new DirectoryListingDto(normal, directories, parent);
    }

    private static DirectoryListingDto ListDrives()
    {
        DirectoryEntryDto[] drives = [.. DriveInfo.GetDrives()
            .Where(drive => drive.IsReady)
            .Select(drive => new DirectoryEntryDto(drive.Name, drive.RootDirectory.FullName))];
        return new DirectoryListingDto(string.Empty, drives);
    }
}
