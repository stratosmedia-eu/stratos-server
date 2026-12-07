// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;

namespace Stratos.MediaServer.Configuration;

/// <summary>Picks the name a server shows: the configured one, else one derived from the machine (GAPS #137).</summary>
public static class ServerNaming
{
    /// <summary>The longest derived name, in characters.</summary>
    public const int MaxLength = 32;

    /// <summary>Returns the configured name when set, else the cleaned machine name, else the fixed default.</summary>
    /// <param name="configured">The value of <c>Stratos:ServerName</c>; empty when the admin set none.</param>
    /// <param name="machineName">The machine's host name.</param>
    /// <returns>The name to show to clients; never empty.</returns>
    public static string Resolve(string? configured, string? machineName)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured.Trim();
        }

        var cleaned = Clean(machineName);
        if (cleaned.Length == 0 || IsContainerId(cleaned))
        {
            return StratosOptions.DefaultServerName;
        }

        return cleaned.Length > MaxLength ? cleaned[..MaxLength].TrimEnd('-', '_') : cleaned;
    }

    // A Docker container's host name is its ID: 12 or 64 lowercase hex characters. That tells a user nothing.
    private static bool IsContainerId(string name) =>
        name.Length is 12 or 64 && name.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string Clean(string? machineName)
    {
        if (string.IsNullOrWhiteSpace(machineName))
        {
            return string.Empty;
        }

        // Keep the first label of a dotted name; keep letters, digits and single hyphens or underscores.
        var host = machineName.Trim();
        var dot = host.IndexOf('.', StringComparison.Ordinal);
        if (dot > 0)
        {
            host = host[..dot];
        }

        var builder = new StringBuilder(host.Length);
        foreach (var c in host)
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(c);
            }
            else if (c is '-' or '_' && builder.Length > 0 && builder[^1] is not ('-' or '_'))
            {
                builder.Append(c);
            }
        }

        var text = builder.ToString().Trim('-', '_');
        return text;
    }
}
