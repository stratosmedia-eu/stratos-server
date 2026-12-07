// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Libraries;

/// <summary>
/// The text rules of root locations (LIB-02.1): one written form per location, and how two locations compare.
/// Pure string work: nothing here touches the file system.
/// </summary>
/// <remarks>
/// <para>
/// <b>Normal form.</b> A Unix path keeps <c>/</c> and loses empty and <c>.</c> segments and the trailing separator
/// (<c>/media//movies/./</c> → <c>/media/movies</c>). A Windows path uses <c>\</c>, an upper-case drive letter, and no
/// trailing separator except after the drive (<c>d:/Media/</c> → <c>D:\Media</c>, <c>D:\</c> stays). A UNC path keeps
/// <c>\\server\share</c> and the same rules. An SMB address gets a lower-case host, no default port, no trailing slash,
/// and its names unescaped, with only <c>%</c> and <c>#</c> escaped again so that the form is stable.
/// </para>
/// <para>
/// <b>Case.</b> SMB shares and Windows paths compare without case. Unix paths compare by case, except on macOS, whose
/// default file system does not tell case apart.
/// </para>
/// </remarks>
public static class RootLocation
{
    /// <summary>The port of SMB, left out of the normal form.</summary>
    public const int DefaultSmbPort = 445;

    private const string SmbPrefix = "smb://";

    private static readonly System.Buffers.SearchValues<char> _smbReserved = System.Buffers.SearchValues.Create("<>:\"|?*\\");

    /// <summary>Brings a location into its normal form.</summary>
    /// <param name="kind">The kind of the root.</param>
    /// <param name="location">The location, already trimmed.</param>
    /// <returns>The normal form, or <c>null</c> when the location has no valid form of its kind.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="location"/> is <c>null</c>.</exception>
    public static string? Normalize(StorageKind kind, string location)
    {
        ArgumentNullException.ThrowIfNull(location);
        return kind == StorageKind.Smb ? NormalizeSmb(location) : NormalizeLocal(location);
    }

    /// <summary>Gets how locations of a kind compare.</summary>
    /// <param name="kind">The kind of the roots.</param>
    /// <param name="location">One of the locations, in normal form; its form (Unix or Windows) decides for local roots.</param>
    /// <returns><see cref="StringComparison.OrdinalIgnoreCase"/> or <see cref="StringComparison.Ordinal"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="location"/> is <c>null</c>.</exception>
    public static StringComparison GetComparison(StorageKind kind, string location)
    {
        ArgumentNullException.ThrowIfNull(location);
        var ignoreCase = kind == StorageKind.Smb || !IsUnixPath(location) || OperatingSystem.IsMacOS();
        return ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    }

    /// <summary>Tells whether two locations of one kind, both in normal form, name the same place.</summary>
    /// <param name="kind">The kind of both roots.</param>
    /// <param name="left">One location.</param>
    /// <param name="right">The other location.</param>
    /// <returns><c>true</c> when they are equal under the case rule of the kind.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a location is <c>null</c>.</exception>
    public static bool AreSame(StorageKind kind, string left, string right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return string.Equals(left, right, GetComparison(kind, left));
    }

    /// <summary>Tells whether one location lies inside another or is the same place.</summary>
    /// <param name="kind">The kind of both roots.</param>
    /// <param name="outer">The location that may contain the other, in normal form.</param>
    /// <param name="inner">The location that may lie inside it, in normal form.</param>
    /// <returns><c>true</c> when <paramref name="inner"/> is <paramref name="outer"/> or below it.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a location is <c>null</c>.</exception>
    public static bool Contains(StorageKind kind, string outer, string inner)
    {
        ArgumentNullException.ThrowIfNull(outer);
        ArgumentNullException.ThrowIfNull(inner);

        var comparison = GetComparison(kind, outer);
        if (string.Equals(outer, inner, comparison))
        {
            return true;
        }

        var separator = kind == StorageKind.Local && !IsUnixPath(outer) ? '\\' : '/';
        var prefix = outer.EndsWith(separator) ? outer : outer + separator;
        return inner.StartsWith(prefix, comparison);
    }

    private static bool IsUnixPath(string location) => location.StartsWith('/');

    private static string? NormalizeLocal(string location)
    {
        if (IsUnixPath(location))
        {
            // On Unix a backslash is an ordinary character of a name, so only '/' separates.
            var names = location.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(name => name != ".").ToArray();
            return names.Contains("..") ? null : "/" + string.Join('/', names);
        }

        var isUnc = location.StartsWith(@"\\", StringComparison.Ordinal);
        var isDrive = location.Length >= 3 && char.IsAsciiLetter(location[0]) && location[1] == ':' && location[2] is '\\' or '/';
        if (!isUnc && !isDrive)
        {
            return null;
        }

        var rest = isUnc ? location[2..] : location[3..];

        // \\?\ and \\.\ are device paths, not shares. Checked on the raw text: '.' segments are dropped below.
        if (isUnc && rest.Length >= 2 && rest[0] is '?' or '.' && rest[1] is '\\' or '/')
        {
            return null;
        }

        var parts = rest.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries).Where(name => name != ".").ToArray();
        if (parts.Contains("..") || parts.Any(part => part.Contains(':')))
        {
            return null;
        }

        if (isUnc)
        {
            // A UNC path names at least a server and a share.
            return parts.Length >= 2 ? @"\\" + string.Join('\\', parts) : null;
        }

        return char.ToUpperInvariant(location[0]) + @":\" + string.Join('\\', parts);
    }

    private static string? NormalizeSmb(string location)
    {
        if (!location.StartsWith(SmbPrefix, StringComparison.OrdinalIgnoreCase)
            || !Uri.TryCreate(location, UriKind.Absolute, out var uri)
            || uri.UserInfo.Length > 0
            || uri.Query.Length > 0
            || uri.Fragment.Length > 0
            || uri.IdnHost.Length == 0)
        {
            return null;
        }

        // The names come from the text as written, not from Uri.AbsolutePath, which resolves '..' segments, also escaped
        // ones ('%2e%2e'): that would silently turn one share into another (the same rule as the SMB provider).
        var pathStart = location.IndexOf('/', SmbPrefix.Length);
        var names = pathStart < 0
            ? []
            : location[pathStart..].Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).Where(name => name != ".").ToArray();
        if (names.Length == 0 || names.Any(name => name == ".." || name.AsSpan().ContainsAny(_smbReserved) || name.Any(char.IsControl)))
        {
            return null;
        }

        var text = new StringBuilder(SmbPrefix).Append(uri.IdnHost.ToLowerInvariant());
        if (!uri.IsDefaultPort && uri.Port != DefaultSmbPort)
        {
            text.Append(':').Append(uri.Port);
        }

        foreach (var name in names)
        {
            text.Append('/').Append(name.Replace("%", "%25", StringComparison.Ordinal).Replace("#", "%23", StringComparison.Ordinal));
        }

        return text.ToString();
    }
}
