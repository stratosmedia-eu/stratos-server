// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>
/// One end of a ready tunnel (<c>TUNNEL.md</c>): a byte stream through the relay to the other end. The relay sees what goes
/// through it, so the caller runs TLS 1.3 over <see cref="Stream"/> before any byte of value (section 4). Disposing ends the
/// tunnel from this side.
/// </summary>
public sealed class RelayTunnel : IAsyncDisposable
{
    private readonly TunnelStream _stream;

    internal RelayTunnel(string tunnelId, TunnelStream stream)
    {
        TunnelId = tunnelId;
        _stream = stream;
    }

    /// <summary>Gets the tunnel ID the relay chose.</summary>
    public string TunnelId { get; }

    /// <summary>Gets the byte stream. Its end means the tunnel ended; <see cref="CloseReason"/> then says why, when the relay said.</summary>
    public Stream Stream => _stream;

    /// <summary>Gets the relay's reason for the end (<see cref="TunnelCloseReasons"/>), or <c>null</c> while open or when it gave none.</summary>
    public string? CloseReason => _stream.CloseReason;

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => _stream.DisposeAsync();
}
