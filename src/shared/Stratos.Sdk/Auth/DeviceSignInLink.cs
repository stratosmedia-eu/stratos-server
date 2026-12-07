// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;

namespace Stratos.Sdk.Auth;

/// <summary>
/// The link a TV shows as a QR code for a device sign-in (AUTH-07, DECISIONS.md D-42):
/// <c>stratos://device-sign-in?server=&lt;server ID&gt;#&lt;user code&gt;</c>. It carries the user code only, never the
/// device code. The code travels in the fragment, so that a browser that opens the link sends it to no server.
/// </summary>
public static class DeviceSignInLink
{
    /// <summary>The URI scheme of the Stratos apps.</summary>
    public const string Scheme = "stratos";

    /// <summary>The host part that names this kind of link.</summary>
    public const string Host = "device-sign-in";

    /// <summary>The longest link <see cref="TryParse"/> reads.</summary>
    public const int MaxLength = 200;

    private const string ServerParameter = "server=";

    /// <summary>Builds the link for a user code.</summary>
    /// <param name="serverId">The server the device signs in to, so that a phone signed in to several servers picks the right one.</param>
    /// <param name="userCode">The user code, in any form <see cref="DeviceUserCode.Normalize"/> accepts.</param>
    /// <returns>The link.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="serverId"/> is empty or <paramref name="userCode"/> is not a user code.</exception>
    public static string Create(Guid serverId, string userCode)
    {
        if (serverId == Guid.Empty)
        {
            throw new ArgumentException("A server ID is needed.", nameof(serverId));
        }

        var code = DeviceUserCode.Normalize(userCode) ?? throw new ArgumentException("Not a user code.", nameof(userCode));
        return $"{Scheme}://{Host}?{ServerParameter}{serverId:D}#{DeviceUserCode.Format(code)}";
    }

    /// <summary>Reads a scanned link.</summary>
    /// <param name="link">The text of the QR code.</param>
    /// <param name="serverId">The server the device signs in to.</param>
    /// <param name="userCode">The user code, normalized (<see cref="DeviceUserCode.Normalize"/>).</param>
    /// <returns><c>true</c> when <paramref name="link"/> is a device sign-in link; otherwise <c>false</c>, and nothing is set.</returns>
    public static bool TryParse(string? link, out Guid serverId, [NotNullWhen(true)] out string? userCode)
    {
        serverId = Guid.Empty;
        userCode = null;
        var prefix = $"{Scheme}://{Host}?{ServerParameter}";
        if (link is null || link.Length > MaxLength || !link.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var rest = link.AsSpan(prefix.Length);
        var hash = rest.IndexOf('#');
        if (hash < 0
            || !Guid.TryParseExact(rest[..hash], "D", out var server)
            || server == Guid.Empty
            || DeviceUserCode.Normalize(rest[(hash + 1)..].ToString()) is not { } code)
        {
            return false;
        }

        serverId = server;
        userCode = code;
        return true;
    }
}
