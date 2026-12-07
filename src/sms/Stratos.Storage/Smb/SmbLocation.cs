// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;

namespace Stratos.Storage.Smb;

/// <summary>
/// The parts of an <c>smb://host[:port]/share/folder</c> location, and the path rules of SMB on top of
/// <see cref="StoragePath"/>.
/// </summary>
/// <param name="Host">The host name or IP address of the server.</param>
/// <param name="Port">The TCP port, 445 unless the location names another.</param>
/// <param name="Share">The name of the share.</param>
/// <param name="BasePath">The folder of the root inside the share, with backslashes. Empty for the share itself.</param>
internal sealed record SmbLocation(string Host, int Port, string Share, string BasePath)
{
    /// <summary>The port of SMB over TCP.</summary>
    public const int DefaultPort = 445;

    /// <summary>The character between two folders in an SMB path.</summary>
    private const char SmbSeparator = '\\';

    /// <summary>
    /// Characters no SMB file name contains. A colon would address an alternate data stream of a file,
    /// <c>*</c> and <c>?</c> are wildcards; none of them may come from a caller's path.
    /// </summary>
    private static readonly System.Buffers.SearchValues<char> _reserved = System.Buffers.SearchValues.Create("<>:\"|?*");

    /// <summary>Reads a location.</summary>
    /// <param name="location">The location of a root of kind SMB.</param>
    /// <returns>The parts, or <c>null</c> when the location is not an SMB address with a host and a share.</returns>
    public static SmbLocation? TryParse(string? location)
    {
        const string Prefix = "smb://";
        if (location is null
            || !location.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
            || !Uri.TryCreate(location, UriKind.Absolute, out var uri)
            || uri.UserInfo.Length > 0
            || uri.Query.Length > 0
            || uri.Fragment.Length > 0
            || uri.IdnHost.Length == 0)
        {
            return null;
        }

        // The names come from the text as written, not from Uri.AbsolutePath: Uri resolves '..' segments, also
        // escaped ones ('%2e%2e'), which would silently turn one share into another.
        var pathStart = location.IndexOf('/', Prefix.Length);
        var names = pathStart < 0
            ? []
            : location[pathStart..].Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();
        return names.Length > 0 && names.All(IsValidName)
            ? new(uri.IdnHost, uri.IsDefaultPort ? DefaultPort : uri.Port, names[0], string.Join(SmbSeparator, names.Skip(1)))
            : null;
    }

    /// <summary>Tells whether a path below the root can be sent to an SMB server.</summary>
    /// <param name="path">A path relative to the root.</param>
    /// <returns><c>true</c> when the path is a valid <see cref="StoragePath"/> and none of its names holds a reserved character.</returns>
    public static bool IsValidPath(string? path) => StoragePath.IsValid(path) && !path.AsSpan().ContainsAny(_reserved);

    /// <summary>Tells whether a name the server listed can be part of a path.</summary>
    /// <param name="name">The name of a file or folder.</param>
    /// <returns><c>true</c> when the name is a valid segment without a reserved character.</returns>
    public static bool IsValidName(string name) => StoragePath.IsValidName(name) && !name.AsSpan().ContainsAny(_reserved);

    /// <summary>Turns a path below the root into a path below the share.</summary>
    /// <param name="path">A path for which <see cref="IsValidPath"/> is <c>true</c>.</param>
    /// <returns>The path with backslashes, behind <see cref="BasePath"/>.</returns>
    public string ToSharePath(string path)
    {
        var relative = path.Replace(StoragePath.Separator, SmbSeparator);
        return BasePath.Length == 0 ? relative
            : relative.Length == 0 ? BasePath
            : string.Concat(BasePath, @"\", relative);
    }
}
