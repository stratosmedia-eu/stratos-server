// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.WebSockets;

namespace Stratos.Relay.Protocol;

/// <summary>Where and how a server keeps its registration on one relay (<see cref="RelayServerConnection"/>).</summary>
/// <param name="RelayUri">The relay's endpoint, <c>wss://&lt;relay ID&gt;/relay</c> (plain <c>ws://</c> only in tests).</param>
/// <param name="RelayId">The relay ID the server signs for: the host name it dials and TLS verifies.</param>
/// <param name="ServerId">The server's ID.</param>
public sealed record RelayServerSettings(Uri RelayUri, string RelayId, Guid ServerId)
{
    /// <summary>Gets the capabilities the server's owner allows on this relay; the default is the official set (D-32).</summary>
    public IReadOnlySet<string> AllowedCapabilities { get; init; } = RelayCapabilities.Official;

    /// <summary>Gets the wait before the first reconnect; it doubles after each failed attempt.</summary>
    public TimeSpan InitialBackoff { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Gets the longest wait between reconnects.</summary>
    public TimeSpan MaxBackoff { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets how long the hello and the welcome may take before the attempt is given up.</summary>
    public TimeSpan HandshakeTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets the time between keep-alive pings on the connection.</summary>
    public TimeSpan KeepAliveInterval { get; init; } = TimeSpan.FromSeconds(RelayProtocol.KeepAliveIntervalSeconds);

    /// <summary>
    /// Gets how long the relay may stay silent before the connection is dropped and the server reconnects. Without it a
    /// relay that vanishes without a TCP reset goes unnoticed for minutes.
    /// </summary>
    public TimeSpan KeepAliveTimeout { get; init; } = TimeSpan.FromSeconds(RelayProtocol.KeepAliveTimeoutSeconds);

    /// <summary>
    /// Gets the shared secret of a private relay the owner runs for their own server (SMRS-04), or <c>null</c> for a public
    /// relay. Only a proof bound to each connection is sent; the record prints the type name, never the secret.
    /// </summary>
    public RelayAccessSecret? AccessSecret { get; init; }

    /// <summary>
    /// Gets the source of the server's current certificate from the registration authority (section 13), asked on every
    /// registration so a renewed certificate is used from the next reconnect on. <c>null</c>, or a source that returns
    /// <c>null</c>, registers without one.
    /// </summary>
    public Func<Authority.RelayCertificate?>? Certificate { get; init; }

    /// <summary>
    /// Gets changes to the options of every socket to this relay, signaling and tunnel data connections alike (for example a
    /// certificate pin for a relay with a self-signed certificate, <c>TUNNEL.md</c> section 6.2), or <c>null</c>.
    /// </summary>
    public Action<ClientWebSocketOptions>? ConfigureSocket { get; init; }
}
