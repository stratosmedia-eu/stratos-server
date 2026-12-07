// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>The message types of protocol version 1 (<see cref="RelayEnvelope.Type"/>). A type never changes its meaning.</summary>
public static class RelayMessageTypes
{
    /// <summary>Relay to peer, first message on every connection: the relay's ID and the registration nonce.</summary>
    public const string RelayHello = "relay.hello";

    /// <summary>Server to relay: the signed answer to the hello.</summary>
    public const string ServerRegister = "server.register";

    /// <summary>Relay to server: the registration is accepted; the capabilities this relay offers the server.</summary>
    public const string RelayWelcome = "relay.welcome";

    /// <summary>Server to relay, after the welcome: changes to the list of client keys allowed to ask for the server.</summary>
    public const string ServerClients = "server.clients";

    /// <summary>Either way: why the peer refuses a message. The sender closes the connection after it.</summary>
    public const string Error = "error";

    /// <summary>Client to relay: the signed answer to the hello that asks for one server.</summary>
    public const string ClientConnect = "client.connect";

    /// <summary>Relay to client: the server allows the client; the session ID.</summary>
    public const string RelayConnected = "relay.connected";

    /// <summary>Relay to server: an allowed client asks for a session.</summary>
    public const string SessionOpen = "session.open";

    /// <summary>Client to server through the relay: the client's candidates, once per session.</summary>
    public const string SignalOffer = "signal.offer";

    /// <summary>Server to client through the relay: the server's candidates, once per session.</summary>
    public const string SignalAnswer = "signal.answer";

    /// <summary>Either way through the relay: candidates found later.</summary>
    public const string SignalCandidates = "signal.candidates";

    /// <summary>Relay to both peers: start hole punching after a delay.</summary>
    public const string PunchStart = "punch.start";

    /// <summary>Either way, and from the relay: the session ended.</summary>
    public const string SessionClose = "session.close";
}
