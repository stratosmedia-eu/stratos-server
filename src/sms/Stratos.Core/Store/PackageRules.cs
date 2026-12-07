// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.Mail;
using Stratos.Plugin.Abstractions;

namespace Stratos.Core.Store;

/// <summary>The value checks the catalog and the package formats share (ORB-01).</summary>
internal static class PackageRules
{
    /// <summary>The longest name, in characters.</summary>
    public const int MaxNameLength = 100;

    /// <summary>Checks a SHA-256 written as 64 lowercase hexadecimal digits.</summary>
    /// <param name="value">The text.</param>
    /// <returns><c>true</c> when it has that form.</returns>
    public static bool IsSha256(string? value) => value is { Length: 64 } && value.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f');

    /// <summary>
    /// Checks a relative path inside a package so that it means the same file on every system: <c>/</c> between folders;
    /// no empty, <c>.</c> or <c>..</c> part; no part ending in a dot or a space (Windows drops them, so <c>.. </c> would
    /// become <c>..</c>); none of <c>\ : &lt; &gt; " | ? *</c> or control characters; no Windows device name (<c>CON</c>,
    /// <c>nul.txt</c>).
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns><c>true</c> when it cannot leave the package's folder on any system.</returns>
    public static bool IsSafePath(string? path) =>
        path is { Length: > 0 and <= 400 }
        && path.Split('/').All(IsSafePart);

    /// <summary>Gets the key two paths share when a case-insensitive or Unicode-normalizing file system would make them one file.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The path in Unicode form C, upper case.</returns>
    public static string FoldedPath(string path) => path.Normalize(System.Text.NormalizationForm.FormC).ToUpperInvariant();

    /// <summary>Checks a text shown to the admin: no control characters and no bidirectional overrides that could disguise it.</summary>
    /// <param name="text">The text.</param>
    /// <param name="maxLength">The longest it may be.</param>
    /// <returns><c>true</c> when it is shown as it reads.</returns>
    public static bool IsDisplayText(string? text, int maxLength) =>
        text is { Length: > 0 } && text.Trim().Length is > 0 && text.Length <= maxLength
        && !text.Any(c => char.IsControl(c) || c is (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069'));

    private static readonly HashSet<string> _deviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static bool IsSafePart(string part) =>
        part.Length > 0
        && part != "." && part != ".."
        && !part.EndsWith('.') && !part.EndsWith(' ')
        && !part.Any(c => char.IsControl(c) || c is '\\' or ':' or '<' or '>' or '"' or '|' or '?' or '*')
        && !_deviceNames.Contains(part.Split('.')[0]);

    /// <summary>Checks a runtime identifier: lowercase letters, digits, and '-', like <c>linux-x64</c>.</summary>
    /// <param name="rid">The identifier.</param>
    /// <returns><c>true</c> when it has that form.</returns>
    public static bool IsRid(string? rid) =>
        rid is { Length: > 0 and <= 40 } && rid.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');

    /// <summary>Checks a maintainer contact: an e-mail address, or an https URL without user name or password.</summary>
    /// <param name="contact">The contact.</param>
    /// <returns><c>true</c> when it has one of the two forms.</returns>
    public static bool IsContact(string? contact) =>
        contact is { Length: > 0 and <= 200 }
        && contact.Trim() == contact
        && ((Uri.TryCreate(contact, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Length > 0 && uri.UserInfo.Length == 0)
            || (!contact.Contains("://", StringComparison.Ordinal) && MailAddress.TryCreate(contact, out var mail) && mail.Address == contact));

    /// <summary>Checks the fields every package description has.</summary>
    /// <param name="id">The package identifier.</param>
    /// <param name="name">The name.</param>
    /// <param name="version">The version.</param>
    /// <param name="minServerVersion">The minimum server version.</param>
    /// <returns><c>true</c> when all of them are valid.</returns>
    public static bool AreValid(string? id, string? name, string? version, string? minServerVersion) =>
        PluginDescriptor.IsValidId(id)
        && IsDisplayText(name, MaxNameLength)
        && PluginDescriptor.IsValidVersion(version)
        && PluginDescriptor.IsValidVersion(minServerVersion);
}
