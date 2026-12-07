// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using SMBLibrary;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.Storage.Smb;

/// <summary>
/// Watches roots on SMB shares with SMB2 CHANGE_NOTIFY (NSRC-06; <see cref="StorageKind.Smb"/>).
/// </summary>
/// <param name="provider">The SMB provider, whose connection pool and location rules the watches use.</param>
/// <remarks>
/// <para>
/// A watch holds one connection of its own to the share and keeps one notification request pending on the root folder,
/// asking for the whole tree below it. Every answer is reported as the paths it names and the request is sent again.
/// </para>
/// <para>
/// <b>It never fails because the share is away.</b> Watching starts at once and connects in the background; when the
/// server cannot be reached, or the connection ends, the watch tries again after a growing pause (2 s up to 5 min) and,
/// once it is back, reports <see cref="StorageChange.LostTrack"/> because changes during the gap were missed. A server
/// that does not support change notifications on the share answers the request with an error; the watch then does
/// the same, so the root is still found by the scheduled scan (LIB-04.2).
/// </para>
/// <para>
/// A notification buffer that overflowed on the server (<c>STATUS_NOTIFY_ENUM_DIR</c>) is reported as
/// <see cref="StorageChange.LostTrack"/> too. Changes made through the share's own server are reported at once; changes
/// made on the NAS's disks directly are reported when the NAS notices them, which not every NAS does.
/// </para>
/// </remarks>
public sealed class SmbStorageWatcher(SmbStorageProvider provider) : IStorageWatcher
{
    /// <inheritdoc/>
    public StorageKind Kind => StorageKind.Smb;

    /// <inheritdoc/>
    public Result<IDisposable> Watch(StorageRoot root, Action<StorageChange> onChange)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(onChange);
        if (root.Kind != StorageKind.Smb)
        {
            throw new ArgumentException($"The SMB storage watcher cannot watch a root of kind '{root.Kind}'.", nameof(root));
        }

        return SmbLocation.TryParse(root.Location) is { } location
            ? Result.Success<IDisposable>(new SmbWatch(provider.Pool, SmbShareKey.For(location, root.Credentials), location.BasePath, onChange, provider.Options.WatchRenewalInterval))
            : StorageErrors.Offline("The location is not an address of the form smb://host/share/folder.");
    }

    /// <summary>Turns the buffer of a notification into the paths it names, relative to the watched root.</summary>
    /// <param name="buffer">The answer of the server, a list of <see cref="FileNotifyInformation"/>.</param>
    /// <returns>
    /// One change per entry, with the deepest valid path that contains it (like the local watcher);
    /// <see cref="StorageChange.LostTrack"/> for an empty or unreadable buffer.
    /// </returns>
    internal static IReadOnlyList<StorageChange> ToChanges(byte[]? buffer)
    {
        if (buffer is null || buffer.Length == 0)
        {
            return [StorageChange.LostTrack];
        }

        List<FileNotifyInformation> entries;
        try
        {
            entries = FileNotifyInformation.ReadList(buffer, 0);
        }
        catch (Exception exception) when (exception is ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            return [StorageChange.LostTrack];
        }

        return [.. entries.Select(entry => new StorageChange(ToStoragePath(entry.FileName)))];
    }

    /// <summary>Turns a name from a notification (backslashes) into the deepest valid storage path that contains it.</summary>
    /// <param name="name">The name below the watched folder.</param>
    /// <returns>The path; empty for the root itself.</returns>
    internal static string ToStoragePath(string? name)
    {
        var path = StoragePath.Root;
        foreach (var segment in (name ?? string.Empty).Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!SmbLocation.IsValidName(segment))
            {
                break;
            }

            path = StoragePath.Combine(path, segment);
        }

        return path;
    }
}
