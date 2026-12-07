// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>The fixed numbers of the media relay tunnel (<c>TUNNEL.md</c>, D-32).</summary>
public static class TunnelProtocol
{
    /// <summary>The path of a data connection on the relay. A relay with the media relay off has no such endpoint (plain 404).</summary>
    public const string Path = "/relay/tunnel";

    /// <summary>
    /// The largest payload of one binary frame in the byte phase (64 KiB). The relay stops reading one byte past it and ends
    /// the tunnel with 1009; peers send far less (one TLS record per frame).
    /// </summary>
    public const int MaxFrameBytes = 65_536;

    /// <summary>The most bytes a peer puts in one frame: one TLS record of 16 KiB plus its overhead fits.</summary>
    public const int PeerFrameBytes = 16_384 + 512;

    /// <summary>The length in bytes of a tunnel ID.</summary>
    public const int TunnelIdBytes = 16;

    /// <summary>The length in bytes of a join secret.</summary>
    public const int JoinSecretBytes = 32;

    /// <summary>The default seconds from <c>tunnel.open</c> to the server's <c>server.join</c>; the join secret is valid that long.</summary>
    public const int DefaultJoinTimeoutSeconds = 10;

    /// <summary>
    /// The data-connection endpoint of the relay whose signaling endpoint is <paramref name="signalingUri"/>: the same scheme,
    /// host and port, with the path <see cref="Path"/>.
    /// </summary>
    /// <param name="signalingUri">The relay's signaling endpoint, <c>wss://&lt;relay ID&gt;/relay</c>.</param>
    /// <returns>The data-connection endpoint.</returns>
    public static Uri DataUri(Uri signalingUri)
    {
        ArgumentNullException.ThrowIfNull(signalingUri);
        return new UriBuilder(signalingUri) { Path = Path, Query = string.Empty, Fragment = string.Empty }.Uri;
    }
}
