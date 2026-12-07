// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;

namespace Stratos.MediaServer.Diagnostics;

/// <summary>
/// Removes what must not leave the machine from the text of a diagnostics bundle (ADM-02): tokens, passwords, API keys,
/// credentials in addresses, e-mail addresses, the last part of IP addresses, and the paths of the server's folders and of
/// the libraries.
/// </summary>
/// <remarks>
/// It works on the text of a line, so it also covers a secret that a log line quotes by accident. It errs on the side of
/// removing too much.
/// </remarks>
internal sealed partial class Redactor
{
    /// <summary>The text that replaces a secret.</summary>
    public const string Mask = "***";

    private readonly (string Path, string Label)[] _folders;

    /// <summary>Creates a redactor that knows the folders to hide.</summary>
    /// <param name="folders">Absolute paths and the label that stands for each (<c>&lt;data&gt;</c>); longer paths are replaced first.</param>
    public Redactor(IEnumerable<(string Path, string Label)> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);
        _folders =
        [
            .. folders
                .Where(folder => !string.IsNullOrWhiteSpace(folder.Path) && folder.Path.Length > 1)
                .Select(folder => (Path.TrimEndingDirectorySeparator(folder.Path), folder.Label))
                .OrderByDescending(folder => folder.Item1.Length),
        ];
    }

    /// <summary>Tells whether a configuration key holds a secret by its name.</summary>
    /// <param name="key">The key, with <c>:</c> between its parts.</param>
    /// <returns><c>true</c> when the key must be masked whatever its value is.</returns>
    public static bool IsSecretKey(string key) => SecretKey().IsMatch(key);

    /// <summary>Redacts a piece of text.</summary>
    /// <param name="text">A log line, a configuration value, or any text of the bundle.</param>
    /// <returns>The text without secrets.</returns>
    public string Redact(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var result = text;
        foreach (var (path, label) in _folders)
        {
            // Both separators: JSON log lines write a Windows path with escaped backslashes.
            result = result.Replace(path, label, StringComparison.OrdinalIgnoreCase)
                .Replace(path.Replace("\\", "\\\\", StringComparison.Ordinal), label, StringComparison.OrdinalIgnoreCase);
        }

        result = UrlCredentials().Replace(result, "$1" + Mask + "@");
        result = BearerToken().Replace(result, "$1" + Mask);
        result = JsonWebToken().Replace(result, Mask);
        result = NamedSecret().Replace(result, "$1" + Mask);
        result = EmailAddress().Replace(result, "<email>");
        result = Ipv4Address().Replace(result, "$1.x.x");
        return result;
    }

    [GeneratedRegex(@"(?i)(^|[:._\-\[])(password|passwd|pwd|secret|token|apikey|api_key|api-key|accesskey|credentials?|authorization|connectionstring|x-emby-token|x-mediabrowser-token|private[_-]?key)$")]
    private static partial Regex SecretKey();

    // scheme://user:password@host
    [GeneratedRegex(@"(://)[^/\s:@""']+:[^/\s@""']*@")]
    private static partial Regex UrlCredentials();

    [GeneratedRegex(@"(?i)(bearer\s+)[A-Za-z0-9._~+/=\-]{8,}")]
    private static partial Regex BearerToken();

    [GeneratedRegex(@"eyJ[A-Za-z0-9_\-]{5,}\.[A-Za-z0-9_\-]{5,}\.[A-Za-z0-9_\-]*")]
    private static partial Regex JsonWebToken();

    // key=value, key: value, "key":"value", and the Jellyfin forms (api_key=, X-Emby-Token:, Token="...")
    [GeneratedRegex(@"(?i)\b((?:[a-z0-9_\-\.]*?)(?:password|passwd|pwd|secret|token|apikey|api_key|api-key|accesskey|credential|authorization|connectionstring|private[_-]?key|x-emby-token|x-mediabrowser-token)[a-z0-9_\-\.]*[""']?\s*[:=]\s*[""']?)([^&\s""',;}]+)")]
    private static partial Regex NamedSecret();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")]
    private static partial Regex EmailAddress();

    // Keep the network (the first two parts) for diagnosis; hide the host. Loopback stays readable.
    [GeneratedRegex(@"\b(?!127\.0\.0\.)(\d{1,3}\.\d{1,3})\.\d{1,3}\.\d{1,3}\b")]
    private static partial Regex Ipv4Address();
}
