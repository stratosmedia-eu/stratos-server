// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;

namespace Stratos.MediaEngine.Commands;

/// <summary>
/// What FFmpeg or ffprobe reads: a local file, or a loopback HTTP URL that the server itself serves (DECISIONS.md D-11).
/// </summary>
/// <remarks>
/// <para>
/// Probe and transcode code takes a <see cref="MediaInput"/> and never cares which kind it is, so a storage provider
/// whose files are not local (SMB) plugs in later by serving them on a loopback URL (NSRC-04) without changes there.
/// Phase 1 only creates local inputs.
/// </para>
/// <para>
/// Both kinds are checked when they are created, so a command can never read a relative path (which could start with
/// <c>-</c> and be read as an option) or a URL on another host (which would turn FFmpeg into a way to reach the
/// network).
/// </para>
/// </remarks>
public sealed class MediaInput
{
    private MediaInput(MediaInputKind kind, string location)
    {
        Kind = kind;
        Location = location;
    }

    /// <summary>Gets which kind of input this is.</summary>
    public MediaInputKind Kind { get; }

    /// <summary>Gets the absolute file path, or the absolute URL (with its token), exactly as given.</summary>
    public string Location { get; }

    /// <summary>
    /// Gets the argument FFmpeg receives after <c>-i</c>: <c>file:</c> and the path for a file (so no part of the
    /// name is read as an option or another protocol), or the URL.
    /// </summary>
    internal string Argument => Kind == MediaInputKind.File ? "file:" + Location : Location;

    /// <summary>Gets the FFmpeg protocols this input may use (<c>-protocol_whitelist</c>): nothing beyond what it needs.</summary>
    internal string AllowedProtocols => Kind == MediaInputKind.File ? "file" : "http,tcp";

    /// <summary>Gets the part of <see cref="Location"/> that must never reach a log: the URL's query (the job token), or <c>null</c>.</summary>
    internal string? Secret => Kind == MediaInputKind.LoopbackHttp && new Uri(Location).Query is { Length: > 1 } query ? query[1..] : null;

    /// <summary>Creates an input for a file on this server.</summary>
    /// <param name="path">The absolute path of the file. Any character a file system allows is fine.</param>
    /// <returns>The input.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is empty, not fully qualified, or contains a NUL character.</exception>
    public static MediaInput FromFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (path.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("A file path cannot contain a NUL character.", nameof(path));
        }

        if (!Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException("FFmpeg only gets absolute file paths.", nameof(path));
        }

        return new MediaInput(MediaInputKind.File, path);
    }

    /// <summary>Creates an input for a URL that this server serves to itself on the loopback interface.</summary>
    /// <param name="url">
    /// An absolute <c>http</c> URL whose host is a loopback IP address (<c>127.0.0.0/8</c> or <c>::1</c>), with a
    /// port, without user information or fragment. Its query may carry a short-lived job token (NSRC-04); the
    /// runner keeps that token out of its logs.
    /// </param>
    /// <returns>The input.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="url"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="url"/> is not such a URL. Host names, <c>localhost</c> included, are refused: a name can resolve elsewhere.</exception>
    public static MediaInput FromLoopbackUrl(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (!url.IsAbsoluteUri || url.Scheme != Uri.UriSchemeHttp)
        {
            throw new ArgumentException("A media input URL must be an absolute http URL.", nameof(url));
        }

        if (url.HostNameType is not (UriHostNameType.IPv4 or UriHostNameType.IPv6)
            || !IPAddress.TryParse(url.IdnHost, out var address)
            || !IPAddress.IsLoopback(address))
        {
            throw new ArgumentException("A media input URL must name a loopback IP address (127.0.0.1 or ::1).", nameof(url));
        }

        if (url.UserInfo.Length > 0 || url.Fragment.Length > 0)
        {
            throw new ArgumentException("A media input URL cannot have user information or a fragment.", nameof(url));
        }

        return new MediaInput(MediaInputKind.LoopbackHttp, url.AbsoluteUri);
    }

    /// <summary>Returns the input for logs: the path, or the URL without its query.</summary>
    /// <returns>A text without the job token.</returns>
    public override string ToString() => Secret is null ? Location : Location.Replace(Secret, "***", StringComparison.Ordinal);
}
