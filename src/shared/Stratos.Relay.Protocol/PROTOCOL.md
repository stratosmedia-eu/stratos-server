<!-- SPDX-License-Identifier: MIT -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->
# Stratos relay protocol, version 1

The signaling protocol between a Stratos server (or, later, a client) and a Stratos Media Relay Server (SMRS). This
document and the package beside it (`Stratos.Relay.Protocol`, MIT) are the reference; another implementation that follows
this text interoperates. Decisions behind it: D-23 (open, federated relays), D-32 (capabilities, hostile relays, headless
relays), D-43 (no reflection). Card: SMRS-01.

**Scope of version 1:** the connection, the server's registration by challenge and response, the capability
announcement, the server's list of allowed client keys (SMRS-01); client connections, sessions and the signaling between a
client and a server, STUN and hole-punch coordination, and the client's NAT check (SMRS-02, sections 9 to 11); proof of work,
private relays and the relay's abuse limits (SMRS-04, section 12); the registration authority's certificates, revocation list and
federation allowlist (SMRS-03, section 13); clusters (SMRS-05, section 14); the media relay tunnel of the `media-relay` capability
(section 15, specified in `TUNNEL.md`). TLS by ACME (SMRS-02.6) and paired relays for the filtering test (02.5b) come later.

## 1. Design goals

1. **A relay is never trusted** (D-32). A hostile relay can at most refuse service: it learns no secret it could reuse,
   cannot make a server sign anything but its own registration for that relay, and cannot add a capability the server's
   owner did not allow.
2. **Small and strict.** Every message is one small JSON object; anything else closes the connection.
3. **Open.** No .NET-specific framing (not SignalR), so outside apps and TV clients can implement it.

## 2. Transport

- **WebSocket over TLS** (`wss://<relay-id>/relay`), TLS 1.3 only (SMRS-02.6). The relay's host name is its **relay ID**
  (section 4.1).
- **Version negotiation is the WebSocket subprotocol.** The peer offers the versions it speaks in
  `Sec-WebSocket-Protocol` (`stratos-relay.v1`, later also `stratos-relay.v2`, …); the relay accepts the highest one it
  speaks. When it speaks none of them it refuses the upgrade with a plain `400 Bad Request`, before any message. Every
  message on the connection then carries that version in its `v` field; a message with another `v` is
  `unsupported_version`.
- **One message per WebSocket text frame** (a message may arrive in several fragments; the relay joins them).
  Binary frames are refused (`malformed`); the only exception is the byte phase of a tunnel's data connection (section 15).
- **Size cap:** a message is at most **2048 bytes** of UTF-8 (`RelayProtocol.MaxMessageBytes`). The relay stops reading
  one byte past the cap and refuses the message (`too_large`), so a peer cannot make it allocate more.
- A plain HTTP request to `/relay` (no upgrade) gets the relay's plain `404 Not Found`, like every unknown path. A relay
  whose operator has not set a relay ID has no `/relay` endpoint at all.
- WebSocket keep-alive pings every 30 seconds. A relay limits the messages per connection (`Relay:MessagesPerMinutePerConnection`,
  then `limit_exceeded`) and the upgrades per address (section 8); proof of work comes with SMRS-04.

## 3. Messages

Every message is a JSON object with the envelope fields first:

| Field | Type | Rule |
|---|---|---|
| `v` | integer | The negotiated version, `1`. |
| `type` | string | 1 to 32 characters of `a-z 0-9 . _ -`. |

**Parser rules** (`RelayMessageParser`, `RelayMessageReader`), in this order: size; valid JSON with an object at the top;
no property twice; nesting at most 8 levels; `v` and `type` present and well-formed; `v` equal to the negotiated
version; `type` the one the connection expects now; every required field present, not `null`, of its type. Fields a
version does not define are ignored (a later minor addition can add an optional field; a new required field or a changed
meaning needs a new version). Binary values are **unpadded base64url** in their one canonical spelling (no padding, no
white space, no stray bits), and each has a fixed length. Text is compared ordinally.

### 3.1 `relay.hello` (relay → peer, the first message on every connection)

```json
{"v":1,"type":"relay.hello","relayId":"eu-fra-1.relay.stratosmedia.eu","nonce":"<43 chars: 32 bytes>"}
```

| Field | Rule |
|---|---|
| `relayId` | The relay's ID (section 4.1). |
| `nonce` | 32 bytes from a cryptographic random generator, fresh for this connection. |
| `powBits` | Optional, integer 1 to 24: the proof-of-work difficulty the answer must meet (section 12.1). Left out when the relay asks for none. A negative value is `malformed`; above 24 the peer refuses the hello with `limit_exceeded` and closes. |

### 3.2 `server.register` (server → relay, the answer to the hello)

```json
{"v":1,"type":"server.register","serverId":"019a3b4c-5d6e-7f80-9a1b-2c3d4e5f6a7b",
 "publicKey":"<43 chars: 32 bytes>","timestampMs":1793450000000,"signature":"<86 chars: 64 bytes>"}
```

| Field | Rule |
|---|---|
| `serverId` | The server's ID, a UUID in its lowercase 36-character form; never the all-zero UUID. |
| `publicKey` | The server's Ed25519 public key, 32 bytes. |
| `timestampMs` | When the server signed, milliseconds since the Unix epoch, UTC. |
| `signature` | Ed25519 signature over the registration transcript (section 4.2), 64 bytes. |
| `pow` | Optional: the proof of work for the hello's `powBits`, 8 bytes (section 12.1). Required when the hello has `powBits`. |
| `access` | Optional: the access proof for a private relay, 32 bytes (section 12.2). A public relay ignores it. |
| `certificate` | Optional: the server's certificate from the registration authority, 236 characters (section 13.2). Required by a relay that trusts an authority; any other relay ignores it. |

The answer deliberately does **not** repeat the relay ID or the nonce: the relay rebuilds the transcript from its own
values, so an answer made for another relay or another connection cannot verify.

### 3.3 `relay.welcome` (relay → server, the registration is accepted)

```json
{"v":1,"type":"relay.welcome","capabilities":["connection-help"]}
```

`capabilities`: the capabilities this relay offers **this server** (operators may switch services per group, D-23); at
most 8 names, none twice, each defined in section 5.

### 3.4 `server.clients` (server → relay, any number of times after the welcome)

```json
{"v":1,"type":"server.clients","add":["<43 chars>"],"remove":["<43 chars>"]}
```

The Ed25519 public keys of the clients (devices) allowed to ask the relay for this server. Both lists are optional; at
most 32 keys in one message, added and removed together. Removals apply before additions. The list belongs to the
connection, starts empty on each one, and holds at most 1024 keys. A message with one invalid key is refused whole and
changes nothing. The relay learns public keys only; it never needs a token, a password or a private key.

### 3.5 `error` (either way)

```json
{"v":1,"type":"error","code":"registration_refused","message":"The registration was refused."}
```

`code` is one of section 6; `message` is an optional English sentence for logs that never repeats the refused message.
The sender closes the connection right after an `error`.

## 4. Registration

### 4.1 Relay ID

The relay's public host name in lowercase ASCII: DNS labels of `a-z 0-9 -`, 1 to 63 characters each, no hyphen at
either end, at most 253 characters in total, no trailing dot, no port (`RelayIds`). Examples: `eu-fra-1.relay.stratosmedia.eu`,
`relay.example.org`. The operator sets it (`Relay:RelayId`); a server uses the host name it dialed and TLS verified.
It goes into the transcript, which binds every signature to one relay. When relays get pinned Ed25519 identity keys in
the federation directory (RFED-04, D-32), a version 2 may add the relay's key to the transcript.

### 4.2 Transcript

The bytes the server signs and the relay verifies (`RelayRegistrationTranscript`). Each field is written as a 4-byte
big-endian unsigned length followed by its bytes, in this order:

| # | Field | Bytes |
|---|---|---|
| 1 | Domain label `stratos-relay-register-v1` | 25, ASCII |
| 2 | Relay ID | 1 to 253, ASCII |
| 3 | Nonce | 32 |
| 4 | Server ID | 16, RFC 9562 byte order (the hex digits of the UUID text, in order) |
| 5 | Public key | 32 |
| 6 | Timestamp | 8, signed big-endian milliseconds since the Unix epoch |

Why this shape: the length prefixes make the encoding injective (no two different field lists give the same bytes);
the domain label separates this signature from every other use of the server's key; and because the transcript starts
with the bytes `00 00 00 19`, it can never be the signing input of a JWT (which starts with `eyJ`) or of another
ASCII format the server signs.

### 4.3 Flow

1. The peer opens the WebSocket with the subprotocol. The relay creates a **challenge** for this connection: a fresh
   32-byte nonce, the time it was issued, and a lifetime of at most **30 seconds** (`RelayProtocol.MaxChallengeLifetimeMs`).
   It sends `relay.hello`.
2. **The server** (`RelayRegistrationSigner`) checks the hello: `relayId` must equal the relay it connected to
   (`wrong_relay` otherwise), and `nonce` must be exactly 32 canonical bytes (`malformed` otherwise). It builds the
   transcript itself from that relay ID and nonce, its own server ID, its own public key and its clock, signs it with its
   Ed25519 identity key, and sends `server.register`. It signs nothing else, ever, on this protocol.
3. **The relay** (`RelayRegistrationChallenge.TryVerify`) checks, cheapest first:
   1. The challenge was not used yet. The first answer uses it up, **whatever the result**; a second answer on the same
      connection is `registration_refused` (the relay has closed by then anyway).
   2. The answer came within the lifetime. A peer that sends nothing in time is dropped without a message; an answer
      that is checked after the lifetime is `challenge_expired`.
   3. `serverId`, `publicKey`, `signature`, and `pow` and `access` when present, are in their exact forms (`malformed`).
   4. A private relay: the access proof (section 12.2), compared in constant time (`access_refused`).
   5. When the hello asked for work: the proof of work, one hash (section 12.1, `pow_refused`).
   6. `timestampMs` is within **±5 minutes** of the relay's clock (`clock_skew`). Freshness comes from the nonce; this only
      turns a badly wrong server clock into a clear error.
   7. The Ed25519 signature verifies over the transcript built from **the relay's own ID and this connection's own
      nonce** (`registration_refused` otherwise, without saying why).
4. **Key pin (trust on first use):** the first verified registration of a server ID pins its public key on the relay.
   A later registration of the same server ID must bring the same key (compared in constant time); another key is
   `key_mismatch` and is logged for the operator with the server ID. Only the relay's operator can remove a pin (a
   command line comes with the relay's administration card); nothing on the network can.
5. The relay sends `relay.welcome`. The connection is now the server's registered connection; it may send
   `server.clients`. Anything else is `unexpected_message`.

### 4.4 What each check protects against

| Attack | Stopped by |
|---|---|
| Replay of a captured answer on a new connection | The nonce is per connection and never in the answer: the relay verifies against its own nonce. |
| Second answer on the same connection | Single-use challenge. |
| Late answer, slow handshake that holds a connection | 30-second lifetime, then the connection is dropped. |
| Relay in the middle: hostile relay A forwards relay B's hello to the server | The server answers only a hello with A's ID (the relay it dialed): `wrong_relay`. |
| Hostile relay A copies B's nonce into its own hello and passes the signature on to B | The transcript holds A's ID; B verifies with its own ID and refuses. |
| Hostile relay makes the server sign chosen bytes | The server signs only the fixed transcript; the relay chooses 32 nonce bytes in a fixed position after the domain label. |
| Signature reused as a JWT or another signed format of the server | Domain label and binary length prefix (section 4.2). |
| Someone registers a known server ID with their own key, after the server | Key pin: `key_mismatch`. |
| Malformed or huge input to the parser | Size cap before parsing, strict parser, fuzz tests. |

## 5. Capabilities (D-32)

| Name | Meaning |
|---|---|
| `connection-help` | Rendezvous, STUN and hole-punch signaling. Never media. |
| `media-relay` | End-to-end encrypted streams pass through the relay (section 15, `TUNNEL.md`). Never on an official relay. |

- The **official set**, and the default a server allows on **every** relay, is `connection-help` only. A server uses the
  intersection of what the relay announces and what its owner allowed (`RelayCapabilities.Select`); `media-relay` is used
  only after the owner switched it on for that relay, after the notice D-32 describes. A relay cannot inject a capability.
- An **unknown name** in a welcome is `unknown_capability`: the server sends the error and closes; it never skips the
  name silently. A name never changes its meaning; a new capability comes with a new protocol version (subprotocol).
- More than 8 names is `limit_exceeded`; a name listed twice is `malformed`.

## 6. Error codes

| Code | Meaning | Relay closes with |
|---|---|---|
| `malformed` | Not valid JSON, a required field missing, `null` or of the wrong type, a value not in its form, a binary frame. | 1002 protocol error |
| `too_large` | Over 2048 bytes. | 1009 message too big |
| `unsupported_version` | `v` is not the negotiated version. | 1002 |
| `unexpected_message` | A valid message, but not the type expected now. | 1002 |
| `registration_refused` | Signature does not verify for this relay and nonce, or the challenge was used. | 1008 policy violation |
| `challenge_expired` | The answer came after the challenge's lifetime. | 1008 |
| `clock_skew` | The server's timestamp is more than 5 minutes from the relay's clock. | 1008 |
| `key_mismatch` | The server ID is pinned to another key on this relay. | 1008 |
| `wrong_relay` | (Server to relay) the hello names another relay than the one the server dialed. | the server closes, 1008 |
| `unknown_capability` | (Server to relay) the welcome names a capability this version does not define. | the server closes, 1008 |
| `limit_exceeded` | A limit of this version or relay was passed: a list over its limit (client keys per message or in total, capabilities, candidates), too many new server IDs registered from one address, too many messages on one connection, too many open sessions for one server, a session's candidate messages used up, too many registrations of one server ID or new sessions with one server per minute, or the relay's total of allowed client keys (section 12.3). | 1008 |
| `not_available` | (Relay to client) the server is not registered on this relay, or does not allow the client's key. One code for both (section 9.2). | 1008 |
| `replaced` | (Relay to server) the same server registered again on another connection; this older one is closed (section 9.1). | 1008 |
| `access_refused` | (Relay to peer) the relay is private and the answer has no access proof, or a wrong one (section 12.2). | 1008 |
| `pow_refused` | (Relay to peer) the hello asked for proof of work and the answer has none, or one that misses the difficulty (section 12.1). | 1008 |
| `certificate_refused` | (Relay to server) the relay trusts a registration authority and the registration has no certificate, or one that is out of form, expired, not yet valid, revoked, for another server ID or key, or from an authority the relay does not trust (section 13.6). One code for all reasons. | 1008 |

A code never changes its meaning. The relay may close any connection for: any error above; no answer to the hello within
the challenge lifetime (dropped without a message); a peer that closes; a peer that takes more than 10 seconds to take a
message the relay sends it (dropped); the end of a client's session (1000, after `session.close`); its own shutdown (1001
going away, sent to every open connection so servers reconnect at once).

## 7. Privacy and logging (D-25)

The relay never logs a key, a nonce, a signature, a client key or an address on this protocol. It logs a refusal's code at
debug level, and a `key_mismatch` at warning level with the server ID, because the operator needs that ID to reset a
pin; past 20 such lines in a minute the rest are logged at debug level only, so a stranger cannot fill the log. It keeps the pinned public keys (public data) in its database and the allowed client keys in memory only.
Registered servers, sessions and candidates live in memory only and are never logged: the relay keeps no record of who
connected to whom (D-23, D-25). Candidates name the peers' addresses (host candidates can be private addresses); the relay
passes them to the other peer of the session and to nobody else. The STUN responder logs its port when it starts and
nothing about any request; its per-source limit hashes addresses into fixed counters and stores none (section 10).

A relay does see the **public keys of the devices a server allows** (section 3.4) and the key of each client that connects,
for as long as the server is registered. They are public data and stay in memory, but a device that uses one key with
several servers can be linked across them by a relay that sees those servers. Whether the key that signs `client.connect`
is made per server is decided in the client card; until then this is a known limit and is listed for the privacy review
(LEG-04, `COMP-R2.md` section 2.1).

## 8. Known limits of this version

- **First-use squatting.** Whoever registers a server ID first pins it. Server IDs are not secret, so someone who learns
  one could register it before the real server reaches that relay; the real server then gets `key_mismatch` until the
  operator resets the pin. That is denial of service, not impersonation of an already pinned server. A relay that trusts the
  registration authority (section 13) pins nothing and needs the authority's certificate; **the squatting moves there**, it is not
  gone: whoever confirms a server ID's first registration at the authority (an e-mail round trip) binds it to that address, and
  the real owner then gets `409` until the operator releases the ID (`release-server`, section 13.5). The authority limits how
  often one ID gets a first certificate, but an ID is public (`GET /api/v1/system/info` returns it), so this stays a denial of
  service, not an impersonation. Binding the ID to the key (deriving it from the key) would close it; that is an open design
  question. The next three limits (key rotation, `key_mismatch` as an oracle, the pin table's growth) apply only to relays
  without an authority.
- **Registration cost.** Anyone can create keys and register new server IDs, and each one adds a row to the relay's
  database. A relay therefore limits, by configuration: open signaling connections (`Relay:MaxConnections`, then HTTP 503),
  WebSocket upgrades per address and minute (`Relay:UpgradesPerMinutePerAddress`, then HTTP 429), and new server IDs
  pinned per address and hour (`Relay:NewPinsPerAddressPerHour`, then `limit_exceeded`); an IPv6 address counts as its
  /64. The addresses are kept in memory only. Proof of work and the per-server rules of section 12 raise the cost further;
  a determined attacker with many addresses can still fill the pin table slowly, which the certificates of SMRS-03 close. A
  relay behind a proxy sees the proxy's address, so it limits at the proxy as well.
- **No idle timeout after the welcome.** A registered connection stays open as long as the keep-alive answers; the
  per-server connection rules (SMRS-02.1) decide how many a server may hold.
- **Key rotation.** A server that replaces the key it registers with gets `key_mismatch` on every relay until each
  operator resets its pin; an operator cannot tell that from a squat. A later version adds a message in which the old
  key signs the new one, or SMRS-03 certificates cover it.
- **`key_mismatch` tells which relays a server uses.** Whoever knows a server ID and registers it with any key learns
  whether that relay has it pinned (`key_mismatch`) or not (a welcome, which also squats the ID). Certificates (SMRS-03)
  close both.
- **No TLS channel binding.** The nonce binds an answer to a connection, and TLS authenticates the relay's host name;
  there is no `tls-exporter` binding yet, because the relay host does not expose it. A relay key in the transcript
  (RFED-04) will add a second binding. Until then a server uses one relay per host name, over `wss://` only, with the
  certificate checked for exactly the relay ID: a second TLS service on the same host name (another port, a co-tenant)
  could otherwise forward a relay's hello and hold the server's connection.
- **One server, one connection, per relay.** A second registration of the same server ID on the **same node** replaces the
  first (section 9.1). Two running copies of one server (same key and ID) therefore take turns; each sees `replaced` on the
  other's reconnect. One server process that registers on **several relays** (section 14.1) is a different thing: each relay
  holds one connection of it.
- **The relay is not trusted, and the allowed list does not change that.** The relay received the list from the server, so
  the server's check of the key in `session.open` only catches a relay *bug*: a hostile relay simply names an allowed key.
  What protects the server is the rest of the helper (`RelayServerConnection`, `RelaySessionTracker`): it hands the handler a
  message only for a session it accepted, in the order of section 9.4 (one offer, candidates after it, at most 4 candidate
  messages, the start signal once and only after the server's answer), with at most 32 open sessions and 4 per client key,
  and a session ends after 60 seconds whatever the relay says. Anything else is dropped or the session is closed, and
  never reaches the server's code. The real protections beyond that are the authenticated handshake over the direct
  path (the server's key pinned by the client when it paired, the client's key on the server's list) and the **punching
  budget the peers keep** (section 9.4). A relay that rewrites candidates can only make that connection fail, **provided
  the peers punch only within that budget**: otherwise a relay could make a server send UDP to addresses the relay chose.
- **Keep-alive.** Both ends of every WebSocket (relay, server helper, client helper) send a ping every 30 seconds
  (`RelayProtocol.KeepAliveIntervalSeconds`) and abort the connection after 60 seconds without an answer
  (`KeepAliveTimeoutSeconds`; the relay's values are `Relay:KeepAliveIntervalSeconds` and `Relay:KeepAliveTimeoutSeconds`).
  A relay that vanished without a TCP reset is therefore noticed in about a minute, and the server registers again; a
  server that vanished leaves the relay's registry in the same time.
- **Memory per registered server.** A server may allow 1024 client keys (about 140 KB per registration in strings and
  set entries), so a relay needs about `Relay:MaxConnections` × 150 KB of RAM in the worst case (10,000 connections:
  1.5 GB). Size the host for that, or lower `Relay:MaxConnections`; the relay-wide key budget (`Relay:MaxClientKeysTotal`,
  section 12.3) caps the total above a per-server floor (`Relay:ClientKeysPerServerFloor`, default 64 keys that are not
  charged to it, so a full pool never cuts off a server that needs only a few). The floors add up to at most
  `Relay:MaxConnections` × floor × 140 bytes (10,000 × 64 ≈ 90 MB).
- **One client key, four sessions.** A key on a server's list may hold at most 4 open sessions with that server on one
  relay (`RelayProtocol.MaxSessionsPerClient`); one device cannot take every slot of the server's 32.
- **Removing a client key does not end its open session.** Sessions live at most 60 seconds; the key check happens when a
  session opens.

## 9. Client connections and sessions (SMRS-02.1)

A client (an app on a device) reaches a server through the relay in a **session**: the relay brings the two together, they
exchange their candidates through it, and the relay tells both when to start hole punching. The relay keeps everything about
servers and sessions in memory (no database for signaling); after a restart it starts empty and the servers' reconnects fill
it again within seconds (the server's helper reconnects with backoff from 250 ms, doubling up to 30 s, with ±20 % jitter).

### 9.1 Registry

A registered server's connection is its entry in the relay's registry, with its allowed client keys (section 3.4) and its
open sessions. **One connection per server ID:** a new registration (which passed the key pin) replaces the older connection;
the older one gets `error` `replaced` and is closed, and its sessions end (`gone`). This lets a server whose old connection
died unnoticed come straight back. A relay caps the open sessions per server (`Relay:MaxSessionsPerServer`, default 32;
then the client gets `limit_exceeded`).

### 9.2 Connect

1. The client opens the WebSocket like a server and gets the same `relay.hello` (section 3.1).
2. It answers with `client.connect`, signed over the **connect transcript** (section 9.3):

   ```json
   {"v":1,"type":"client.connect","serverId":"019a3b4c-5d6e-7f80-9a1b-2c3d4e5f6a7b",
    "publicKey":"<43 chars: 32 bytes>","timestampMs":1793450000000,"signature":"<86 chars: 64 bytes>"}
   ```

   `serverId` is the server the client asks for; `publicKey` is the client's (device's) Ed25519 key, the one the server put
   on its allowed list.
3. The relay checks it exactly like a registration (section 4.3, step 3: single use, lifetime, forms, access proof, proof of
   work, clock, signature over its own relay ID and nonce; the challenge is used up by whichever answer comes first). Only **after** the signature, it
   looks the server up: a server that is not registered here and a server that does not allow the key both get
   `not_available`, so a stranger, even one who knows a client's public key, learns nothing about which relays a server uses.
4. The relay opens a session with a fresh **session ID** (16 random bytes, unpadded base64url, 22 characters), sends the
   client `relay.connected` and the server `session.open`:

   ```json
   {"v":1,"type":"relay.connected","session":"<22 chars>"}
   {"v":1,"type":"session.open","session":"<22 chars>","clientKey":"<43 chars>"}
   ```

   The server checks `clientKey` against its own list (the relay is not trusted, section 8) and closes the session when it
   is not there.

### 9.3 Connect transcript

The same layout as the registration transcript (section 4.2) with its own domain label, so a connect signature can never pass
as a registration or the other way round (`RelayConnectTranscript`). The transcript starts with `00 00 00 18`.

| # | Field | Bytes |
|---|---|---|
| 1 | Domain label `stratos-relay-connect-v1` | 24, ASCII |
| 2 | Relay ID | 1 to 253, ASCII |
| 3 | Nonce | 32 |
| 4 | Server ID the client asks for | 16, RFC 9562 byte order |
| 5 | Client public key | 32 |
| 6 | Timestamp | 8, signed big-endian milliseconds since the Unix epoch |

### 9.4 Signaling

Every message names its session. The relay checks each one, writes it again from the parsed fields (unknown fields are
dropped) and passes it to the other peer; it passes nothing else and never sends anything to a candidate address.

| Message | Direction | When |
|---|---|---|
| `signal.offer` `{session, candidates}` | client → server | once, first; 0 to 8 candidates |
| `signal.answer` `{session, candidates}` | server → client | once, after the offer; 0 to 8 candidates |
| `punch.start` `{session, delayMs}` | relay → both | once, right after the relay passed on the answer |
| `signal.candidates` `{session, candidates}` | either way | client after its offer, server after its answer; 1 to 8 candidates; at most 4 messages per side and session |
| `session.close` `{session, reason}` | either way, and relay → both | any time; ends the session |

A **candidate** is one UDP address the peer can be reached at:

```json
{"kind":"srflx","address":"203.0.113.7","port":41000}
```

| Field | Rule |
|---|---|
| `kind` | `host` (an address of the peer's own interface, with its UDP socket's port) or `srflx` (the reflexive address a STUN Binding answer reported, section 10). |
| `address` | IPv4 or IPv6 in its canonical text (as .NET's `IPAddress.ToString()` writes it: lowercase, shortest IPv6 form); no zone, not IPv4-mapped, not unspecified, multicast or 255.255.255.255. |
| `port` | 1 to 65535. |

One candidate out of form makes the whole message `malformed`; more than 8 is `limit_exceeded`.

`punch.start`: both peers start sending to the other's candidates `delayMs` milliseconds after they receive it (0 to 5000;
the relay sends 500). A delay rather than a clock time, so the peers' clocks do not matter. The punching itself, and the
authenticated handshake over the direct path, are the peers' code.

`session.close` `reason`: `closed` (a peer ended it: punching worked or failed, or the server declined), `expired` (the
session's lifetime ended), `gone` (the other peer's connection to the relay ended). The relay passes on a peer's close as
`closed`.

**Punching budget (a rule for the peers, not code of the relay).** The relay's candidates are hints from a party that is
not trusted. The code that punches (the server's and the client's, a later card) must keep to these limits, so that a
hostile relay cannot use a peer to scan or flood other hosts:

- a fixed number of packets per session and per second (a few dozen in all), and none after the 60 seconds of the session;
- never to a loopback or unspecified address, and never to an address the peer would not reach through its default route;
- `srflx` candidates only to global unicast addresses; `host` candidates (private or link-local) only when the peer's own
  interface is on that subnet;
- nothing but the authenticated handshake of the direct connection is sent: no payload before both keys are checked.

### 9.5 Rules

- **Order:** a message out of the order above is `unexpected_message` and closes the sender's connection. On a client
  connection every message must name the client's own session (another ID is `unexpected_message`). On a server connection, a
  message for a session the server does not have (closed or expired meanwhile) is dropped silently, because that can happen
  in a race; it still counts against the connection's message rate.
- **One connection, one session:** a client connection carries one session; when the session ends, the relay sends the
  client `session.close` (unless the client ended it) and closes the connection (1000). A client that leaves ends its session
  and the server gets `gone`.
- **Lifetime:** a session lives at most **60 seconds** from the connect (`RelayProtocol.SessionLifetimeMs`), then both peers
  get `session.close` `expired`. Hole punching takes seconds; a peer that needs another try opens a new session.
- **Slow peers:** a peer that does not take a message within 10 seconds is cut off, so it cannot hold up the other peer.

## 10. STUN (SMRS-02.2)

The relay answers **STUN Binding requests** (RFC 8489) on its UDP port (`Relay:StunPort`, default 3478), so a peer learns its
reflexive address: what its NAT shows the outside for the UDP socket it will punch with. Nothing else of STUN or TURN.

- Only a well-formed **Binding request** is answered (header with two zero bits, length matching the datagram and a multiple
  of 4, magic cookie, attributes that fit). Indications, responses, other methods and anything malformed get no answer.
- The success answer carries **XOR-MAPPED-ADDRESS** (IPv4 and IPv6; an IPv4 peer on the relay's dual-stack socket is
  reported as IPv4) and nothing else: **no SOFTWARE**, no other address.
- **FINGERPRINT:** a request with one that does not match is dropped; a request with a matching one gets one in the answer.
  It must be the last attribute.
- Authentication attributes (USERNAME, MESSAGE-INTEGRITY, …) are understood and ignored: Binding needs no credentials here.
  A comprehension-required attribute (type below 0x8000) the relay does not know gets the 420 error with UNKNOWN-ATTRIBUTES.
- **No amplification:** no answer is ever larger than the request plus the XOR-MAPPED-ADDRESS it reports (12 bytes for IPv4,
  24 for IPv6); an answer that would be is not sent.
- **Per-source limit:** `Relay:StunRequestsPerSecondPerAddress` (default 10; an IPv6 source counts as its /64) and 20,000
  answers per second in total. Source addresses can be forged, so the limit keeps no table per address: each source hashes,
  with a per-process random seed, into one of 65,536 one-second counters.
- Datagrams over 1280 bytes are not read.

The parser and encoder are in the package (`Stratos.Relay.Protocol.Stun`) and tested with the vectors of RFC 5769.

## 11. NAT check (SMRS-02.5a)

Before it offers, a client may check how its NAT maps its socket (`NatMappingCheck`): it sends Binding requests **from the
socket it will punch with** to two relays on different IP addresses at once (retransmitted after 0.5 s and 1 s with the same
transaction ID), and compares the reflexive addresses:

| Result | Meaning | What the client does |
|---|---|---|
| Same address and port | Endpoint-independent mapping | Hole punching is likely to work: offer the candidates. |
| Different port or address | Endpoint-dependent mapping (symmetric NAT) | Hole punching is unlikely to work: skip to the next path. |
| A relay did not answer | Unknown | Try anyway, or another pair of relays. |

An answer counts only when it is a Binding success with the request's transaction ID, from the relay the request went to,
with a valid FINGERPRINT when it has one and a mapped address. Any two relays of the federation will do. The filtering test
(CHANGE-REQUEST answered from another IP) needs paired relays (02.5b, later).

## 12. Abuse protection (SMRS-04)

### 12.1 Proof of work

Before a relay checks a signature, which costs it tens of microseconds, it may ask the peer to spend more than that. The
hello's `powBits` names the difficulty; the answer's `pow` is 8 bytes chosen so that

```
SHA-256( len("stratos-relay-pow-v1") "stratos-relay-pow-v1" len(relayId) relayId len(nonce) nonce pow )
```

starts with at least `powBits` zero bits (the lengths are 4-byte big-endian, as in the transcripts; `pow` is appended
without a length). The relay checks it with **one hash, before the signature** (`RelayProofOfWork`). The relay ID and the
connection's nonce bind the work to one relay and one connection, so it cannot be reused or farmed: work a hostile relay gets
from a server for another relay's nonce fails there, because that relay checks with its own ID.

- **Difficulty:** `Relay:PowBaseBits` (default 10, about a thousand hashes, below a millisecond) while the relay is calm;
  one more bit for each doubling of the relay-wide handshake rate above `Relay:PowLoadThreshold` (default 200 per second),
  up to `Relay:PowMaxBits` (default 18, about 260,000 hashes, a fraction of a second in native code). The rate is the busier
  of the current and the last second, so the difficulty rises within the second a flood starts. `0` turns the work off.
- **Cap:** a hello above 24 bits (`RelayProtocol.MaxPowBits`, about 16 million hashes) is refused by the peer
  (`limit_exceeded`), so a hostile relay cannot make a server or a device spin. The work is a cost, not an identity.
- **Slow peers:** browsers and TVs hash more slowly than native code. An operator who serves TV web clients keeps
  `Relay:PowMaxBits` low enough that the work fits in the 30-second challenge on those devices.

### 12.2 Private relays

An owner who runs a relay for their own server and devices only sets a **shared secret** (`Relay:AccessSecret` from the
environment, or `Relay:AccessSecretFile` for a mounted secret; at least 16 bytes, and **random**, for example the output of
`openssl rand -base64 32`: it is the only gate of the relay. Leading and trailing white space is trimmed in both forms). Every peer then sends

```
access = HMAC-SHA256( key = secret, len("stratos-relay-access-v1") "stratos-relay-access-v1" len(relayId) relayId len(nonce) nonce )
```

and the relay compares it in constant time **before anything else** it does for the peer: no proof of work is checked, no
signature verified, no database read, no registry entry (`access_refused` otherwise). The secret itself never goes over the
wire, and the proof is bound to the connection's nonce. The relay never logs the secret or a proof, and its text form in the
helpers (`RelayAccessSecret`) prints nothing of it. A public relay ignores an `access` field.

The secret covers the signaling WebSocket only. The STUN responder (section 10) still answers any Binding request: it tells
a sender only its own address, is rate-limited per source and never amplifies, and a Binding request has no field for the
secret (STUN short-term credentials would need a username exchange this version does not have). An owner who wants it closed
too limits UDP 3478 to their own networks in the firewall.

### 12.3 Rate limits

| Limit | Setting (default) | Counted | Past it |
|---|---|---|---|
| Open connections | `Relay:MaxConnections` (10,000) | every WebSocket | HTTP 503 before the upgrade |
| Upgrades per address | `Relay:UpgradesPerMinutePerAddress` (10) | every attempt, IPv6 per /64 | HTTP 429 before the upgrade |
| New pins per address | `Relay:NewPinsPerAddressPerHour` (20) | a first registration of a server ID | `limit_exceeded` |
| Registrations per server ID | `Relay:RegistrationsPerMinutePerServer` (6) | only a registration whose signature and pin are good, from any address | `limit_exceeded` |
| New sessions per server ID | `Relay:SessionsPerMinutePerServer` (60) | only a client whose key the server allows, from any address | `limit_exceeded` |
| Allowed client keys, all servers | `Relay:MaxClientKeysTotal` (1,000,000), above `Relay:ClientKeysPerServerFloor` (64) free keys per server | keys of registered servers beyond each one's floor; a leaving server's keys come back | `limit_exceeded` on `server.clients` |
| Messages per connection | `Relay:MessagesPerMinutePerConnection` (600) | every message after the handshake | `limit_exceeded` |

The per-server limits count only what the key holder or an allowed client can cause, so a stranger cannot use up a server's
allowance; strangers are held by the per-address limits and the proof of work. Addresses and server IDs are limiter
partitions in memory that go away when idle; nothing of them is written or logged (D-25).

## 13. Registration authority (SMRS-03)

The **registration authority** binds a server ID to the server's key for a year, after the owner proved an e-mail address
(D-06). It is a small separate service, the only stateful part of connection help; relay nodes check what it signs **offline**,
against its public keys in their configuration (`Relay:AuthorityKeys`), and never ask it during a registration. Everything it
signs uses Ed25519 and transcripts like section 4.2 (a 4-byte big-endian length before each field, a domain label first), each
with its own label, so no signature passes as another kind. The human process of admitting a third-party relay to the
federation (D-32) is outside the software; the authority only signs its result.

### 13.1 Authority keys

Nodes, servers and clients configure 1 to 8 authority public keys (unpadded base64url, separated by commas;
`RelayAuthorityKeys`). Every signed object names the key that signed it, and that key must be one of them. More than one key
lets the authority move to a new key while certificates of the old one are valid. Keys are never fetched from the network.

### 13.2 Server certificate

A fixed 177-byte form, sent as 236 characters of unpadded base64url (`RelayCertificate`):

| Bytes | Field |
|---|---|
| 1 | Format version, `1` |
| 16 | Serial number, random; revocation names it |
| 16 | Server ID, RFC 9562 byte order |
| 32 | Server's Ed25519 public key |
| 8 | Not before, signed big-endian milliseconds since the Unix epoch, UTC |
| 8 | Not after (exclusive) |
| 32 | The authority key that signed it |
| 64 | Signature over the certificate transcript |

Transcript: label `stratos-relay-certificate-v1`, then authority key, serial, server ID, server key, not before, not after.
A certificate with a period over 400 days, or a zero server ID, is out of form. The authority issues certificates for 365 days.

**Check** (`RelayCertificateValidator`), in this order: the named authority key is trusted and the signature verifies; the server
ID and key equal those of the registration whose signature the relay verified; now is not before *not before* minus 5 minutes;
now is before *not after*; the serial is not on the newest revocation list the checker holds.

### 13.3 Revocation list

A JSON document (`RelayRevocationList`), at most 4 MiB:

```json
{"v":1,"authorityKey":"<43>","issuedAtMs":1793450000000,"expiresAtMs":1793536400000,"revoked":["<22>","<22>"],"signature":"<86>"}
```

`revoked` lists the serials of revoked certificates that have not expired yet, in ascending ordinal order of their text, none
twice, at most 100,000. `expiresAtMs` is after `issuedAtMs` and at most 31 days later (the authority uses 24 hours). Transcript:
label `stratos-relay-revocations-v1`, authority key, issued, expires, the number of entries (8 bytes), and the serials' bytes
in list order as one field. A reader verifies the signature before it uses anything of the list.

**Freshness:** a node takes a list only when it verified and was issued **later** than the one it holds, and not more than
5 minutes in the future; so an older list cannot be replayed to bring a revoked certificate back. A list past `expiresAtMs`
**still applies** (revocations do not expire), and the node logs that it has no current list. An operator who prefers to refuse
registrations then sets `Relay:RequireCurrentRevocations`; by default an outage of the authority never stops registrations,
at the price that a revocation the node has not fetched yet is not enforced.

### 13.4 Federation allowlist

The relays admitted to the federation (D-32), same shape (`RelayFederationAllowlist`), at most 10,000 entries in ascending
ordinal order of relay ID:

```json
{"v":1,"authorityKey":"<43>","issuedAtMs":...,"expiresAtMs":...,"relays":[{"relayId":"eu-fra-1.relay.example.org","key":"<43>"}],"signature":"<86>"}
```

Transcript: label `stratos-relay-federation-v1`, authority key, issued, expires, the number of entries, then each relay ID
(ASCII) and key. A relay is admitted when the newest list names its relay ID **with the identity key it proved it holds**
(RFED-04 adds that proof). Being left out of a newer list is the revocation. A node, a server or a client gives a relay that is
not admitted no federation service: no sync, no peer list, no identity trust (SMRS-03.4). The list says nothing about private
relays an owner adds for their own server; those are outside the federation by design (D-32).

### 13.5 Authority API

HTTPS, JSON bodies of at most 4 KB (`application/json`), errors as RFC 9457 problem details with a stable `code`
(`authority.*`). The request routes are rate-limited per address (`Authority:RequestsPerHourPerAddress`, IPv6 per /64). The
authority is meant to run behind the operator's TLS proxy: `Authority:TrustedProxies` (addresses or networks, empty by default)
names the proxies whose `X-Forwarded-For` it believes, one hop, and only then does the limit count the client instead of the
proxy; from any other peer the header is ignored. Renewals have a wider per-address flood guard (20 times the limit) because
their real limit is per server ID, after the signatures verify (`Authority:RenewalsPerDayPerServer`, 10; `429` past it).

| Route | Body | Answer |
|---|---|---|
| `POST /authority/v1/registrations` | `serverId`, `publicKey`, `email`, `timestampMs`, `signature` | 202 `{requestId}`; a 6-digit code goes to the address |
| `POST /authority/v1/registrations/{requestId}/confirm` | `code` | 200 `{certificate}` |
| `POST /authority/v1/renewals` | `certificate`, `newPublicKey`, `timestampMs`, `signature`, `newKeySignature` | 200 `{certificate}` |
| `POST /authority/v1/revocations` | `serverId`, `email` | 202 `{requestId}` |
| `POST /authority/v1/revocations/{requestId}/confirm` | `code` | 204 |
| `GET /authority/v1/revocations` | | the signed revocation list |
| `GET /authority/v1/federation` | | the signed federation allowlist |

- **Registration:** the server signs the transcript label `stratos-authority-register-v1`, authority ID (its host name, like a
  relay ID), server ID, public key, the e-mail address exactly as sent (UTF-8), timestamp (±5 minutes). This proves the key, and
  binds the request to one authority. A server ID with a live certificate, or registered before with another address, is
  `409`. The code works 15 minutes, once, with at most 5 attempts; then the request is gone. A wrong code and an unknown,
  expired or used-up request all get the same `400` `authority.code_refused`. One address gets at most
  `Authority:CodesPerDayPerEmail` registration codes a day, and the authority sends at most `Authority:EmailsPerHour` in all, so
  it cannot be used to flood an inbox. One server ID gets at most `Authority:RegistrationsPerServerPer30Days` (3) first
  certificates in 30 days (`429` `authority.registered_too_often`), so cycling one ID through register and revoke is slow. While
  the authority holds 90,000 unexpired certificates (90 % of what a revocation list holds, so every one of them could be
  revoked and the list still signed) it refuses new registrations with `429` `authority.at_capacity` and logs the count; renewals,
  revocations and the lists are never refused for that reason.
- **Renewal (D-06):** within the last `Authority:RenewalWindowDays` (45) days of a certificate that the authority issued and has
  not revoked, the **current** key signs the transcript label `stratos-authority-renew-v1`, authority ID, current serial, server
  ID, new key, timestamp; the **new** key signs the same bytes (proof that the server holds it; it may be the same key). The
  successor is valid for a year from now; both are accepted until the old one ends (D-06: overlap). A certificate is renewed
  once: a repeat with the same new key returns the same successor (a lost answer), another key is `409`. A revoked or expired
  certificate is `403`, except one that was renewed before it was revoked, which answers `409` `authority.renewed` (either way
  the owner registers again).
- **Revocation by the owner** (D-06: a stolen identity): needs no key. The answer is `202` with a request ID whether or not the
  address is the one the server was registered with, **and also when a limit stops the e-mail**, and the e-mail goes out in the
  background, so the answer tells a stranger nothing (a registered server ID answers `409` to a registration request, and, once all
  its certificates have ended, `202` versus `409` still tells whether an address matches; that smaller leak is accepted). The
  e-mail carries the **request ID** next to the code, so the owner can use a code that someone else's request caused: a flood of
  revocation requests (the server ID and the address are both easy to learn) only hands the owner working codes. Revocation has
  its own e-mail budget (`Authority:RevocationEmailsPerHour`, 100) and its own per-address bucket, so registration traffic can never
  use up the owner's way to revoke. The confirmation revokes every live certificate of the server ID; the next revocation list
  names them, and the owner can then register the server again (with a new key) from the same address.
- **Operator commands** on the authority's machine: `init` (creates the keys, prints the public key nodes configure),
  `show-key`, `admit-relay <relay-id> <key>`, `remove-relay <relay-id>`, `revoke-server <server-id>`, `release-server <server-id>`. `release-server` is the support case (squatting, a lost address): it
  revokes the server ID's live certificates and erases its address binding in one transaction (the revoked certificates stay on the
  list until they expire), so the real owner registers the ID with their own address.

### 13.6 On the relay node

With `Relay:AuthorityKeys` set, a registration must carry a certificate that checks as valid (13.2) for the server ID and key
whose signature the relay verified (section 4.3, after step 7); anything else is `certificate_refused`, logged at debug level
with its reason only. The relay then **pins nothing**: the certificate is the binding, so squatting, key rotation and the pin
table's growth (section 8) do not arise, and a registration needs no database. The node fetches both lists from
`Relay:AuthorityUrl` at start and every `Relay:AuthorityRefreshMinutes` (15), takes only verified newer ones (13.3), and keeps
them in `{DataDir}/authority`, so a restart works without the authority. Without a URL it reads those files again at every
refresh, for an operator who copies signed lists by hand. After every refresh the node also checks the certificate of each
**connected** server again (revocation list, validity period, trusted keys) and ends the registration of one that fails with
`certificate_refused`; the server's helper backs off as for any refusal, and a stolen key that stays connected is stopped by the
next list. A missing or expired list does not end a registration, whatever `Relay:RequireCurrentRevocations` says (that setting
refuses new registrations; an authority outage must not drop every server at once). A list the node does not take is logged as a
warning, at most four a minute, with its reason: not signed by a configured key (check `Relay:AuthorityKeys` after a key rotation),
or signed more than 5 minutes in the future (check the node's clock). Without authority keys, a relay works as before (trust on first use).

### 13.7 Privacy (D-25)

The authority keeps the **server ID** and a **keyed hash of the owner's e-mail address** (HMAC-SHA256 under a key that is not in
the database), never the address itself: it can compare an address a revocation names, and cannot e-mail anyone on its own.
Unconfirmed requests are deleted when their code expires. Certificates and the lists are public. Addresses are rate-limiter
partitions in memory only, and nothing logs an address, a code or a key.

For the privacy review (LEG-04): the operator's **SMTP server** sees, and normally logs, every recipient address and the subject
(which carries the code); that is processing outside this software by the same controller. The rows of `authority_servers` and
`authority_certificates` (a pseudonymous server ID, a public key, a hash of the address) are kept without a time limit; a retention
rule and an owner-initiated erasure (GDPR Art. 17) are needed before an official authority goes live. The hash key lives on the
authority's host, so whoever takes the whole host can test guessed addresses against the hashes; a PostgreSQL on another host is
better in that respect.

## 14. Clusters and failover (SMRS-05)

Several relay nodes can work as one: a client that reaches any node can reach a server registered on any other, and a revocation
one node learns reaches all of them. Nothing in sections 3 to 13 changes for a client or a server, which speak to one node as
before; a node on its own (no `Relay:ClusterNatsUrl`) behaves exactly as without this section. Every cluster feature is an
addition: **a node whose bus is down serves its own connections** and answers `not_available` for servers it cannot find.

### 14.1 Servers on several relays, clients with a failover list

- **Server side.** A server registers on up to 8 relays at once (`RelayServerSet`: one `RelayServerConnection` per relay, each with
  its own backoff, all with the same server ID and key and the same allowed-client list). One relay going down never touches the
  registrations on the others. `RelayServerSet.GetStatus()` reports every relay, registered or not, with the code of its last error:
  a registration that worked on one relay and failed on the other is shown, not hidden.
- **Client side.** A client keeps an **ordered failover list** (`RelayEndpoint`: relay URI, relay ID, optional shared secret of a
  private relay; 1 to 8 entries) and calls `RelayFailover.ConnectAsync`. It tries the relays in the order given, each with a
  whole attempt (connect, offer, the server's answer and the start signal) under its own timeout (`AttemptTimeout`, 10 s by
  default). A relay that cannot be reached, answers with an error (`not_available`, `limit_exceeded`, `access_refused`, anything
  else), closes the session, or is too slow counts as failed, **also when it fails half way**, for example a node killed while
  the client waits for the answer: the next relay gets the whole attempt. When every relay failed, the client gets the last error.
  The order is the caller's policy (a private relay first, then the public ones, D-32); the helper does not reorder or shuffle.

### 14.2 The bus

The nodes of a cluster share a **NATS** server (the relay uses the NATS client `NATS.Client.Core`, Apache-2.0). The operator runs
it; it is not a Stratos service. Subjects start with `stratos.relay.v1`:

| Subject | Who listens | What |
|---|---|---|
| `….server.<server ID, 32 hex>` | the nodes that hold the server, in the queue group `holders` | open requests: **one** holder gets each |
| `….node.<node ID>.*` | one node | answers to its requests, and the frames of the sessions it serves |
| `….revocations`, `….allowlist` | every node with an authority | a signed list a node fetched (14.4) |

A **node ID** is 32 random hex characters made at every start, so a restarted node never receives a dead session's frames. Each
node keeps one subscription for every server registered on it (made when the server registers, ended when its last connection on
the node ends) and one for itself. No subscription, no request: NATS answers a request with no subscriber at once ("no
responders"), which the node reads as `not_available` without waiting for the timeout (`Relay:ClusterOpenTimeoutMs`, default 3000).

**The bus is trusted like the operator's own network.** It carries the server IDs and the device (client) public keys of connecting
clients, the protocol messages of a session (candidates are IP addresses the peers chose to share, exactly what a single relay sees),
and signed lists. Anyone who can publish on it can speak for a node, so: require a sign-in (`Relay:ClusterNatsCredsFile`) and TLS
(`tls://`; a plain `nats://` is for a private network only), and give the NATS account only the subjects above. A node never takes a
list on the bus on trust (14.4); it takes a session frame on trust, like a request from its own client. Nothing else crosses the
bus: no relay secret, no private key, no signature, no nonce, no access proof.

What a bus participant can do (audit A16, L1): inject frames into a session whose ID it has seen, answer an open request before the real
holder (the first reply wins), or ask a holder to open sessions for another node. That reaches signaling only (offers and candidates:
a connect can fail or point at a wrong address); media stays protected by the peers' own encryption and the server key the device
pinned. A node logs one warning at start when its bus is not `tls://` or has no credentials. Per-frame node signatures are the next
step if an operator needs protection against a compromised bus account.

### 14.3 Rendezvous across nodes

A client connects to node A for server S. The signature and the proof of work are checked on A as always (section 9.2, steps 1 to
3). If S is registered on A, nothing changes. Otherwise A asks the cluster, and the node B that holds S does the rest:

1. A publishes an **open** frame to `….server.<S>` with a reply subject on itself: S, the client's verified public key (32 bytes)
   and A's node ID. NATS gives it to **one** node of the holders.
2. B checks what a node always checks: the server is registered here and **allows the key**, the server's session rate
   (`Relay:SessionsPerMinutePerServer`) and session limits (`Relay:MaxSessionsPerServer`, 4 per client key). It opens the session
   with a fresh session ID, sends the server `session.open`, and answers A with **accepted** (session ID, B's node ID) or
   **refused** (`not_available` or `limit_exceeded`). A node never answers its own request (it already looked in its registry).
3. A sends the client `relay.connected` with that session ID. From then on A is a **pipe**: every message the client sends is
   checked for its form (size, text frame, known type, the connection's message rate: section 9.5), then published to B as an
   **up** frame; B runs it through the same session logic as for a client on B (order, one offer, candidate limits, the 60-second
   lifetime). What B's session sends to the client leaves B as a **down** frame and A writes it to the client's socket.
4. The session ends on B as always (close, expiry, the server's departure, the client's departure). B sends a **down-close** frame
   (with the last message, for instance `session.close`) and A closes the client's connection; when the client leaves first, A
   sends **gone** and B's session ends with `gone` for the server.

Frames are one kind byte and a body of at most 2048 + 128 bytes; a longer frame, an unknown kind, or a node ID or code outside
letters, digits, `_` and `-` is dropped. The messages of one session are handled one at a time in the order they arrived, apart from
every other session (a slow peer holds up only its own session); a session that falls 64 frames behind ends. If B disappears, A cannot
tell: the client's attempt times out (14.1) or A ends the pipe at the session's lifetime plus 5 seconds with `session.close`
`expired`. The client's address never leaves A; B sees the client key and A's node ID only.

### 14.4 Revocation fan-out

A node that fetches a newer revocation list (or federation allowlist) from the authority and takes it (section 13.6) publishes the
**signed document** unchanged on `….revocations` (or `….allowlist`). Every other node verifies it **exactly like a document from the
authority**: the authority's signature by a key in `Relay:AuthorityKeys`, a valid period, newer than the one it holds. A document
that fails (a forger on the bus, damage, an old list) is ignored and costs a node one signature check; one that passes is stored,
applied, and **ends the registrations it revokes on that node** (section 13.6). A node never republishes a list it got from the
bus, so there are no loops. The bound on how long a revocation takes to reach every node is the first node's refresh interval
(`Relay:AuthorityRefreshMinutes`) plus the bus delivery time, usually milliseconds; a node that missed the message (bus down, node
starting) takes the list at its own next refresh. Lists a node reads from files (no `Relay:AuthorityUrl`) are not published.

### 14.5 Settings

| Setting | Default | |
|---|---|---|
| `Relay:ClusterNatsUrl` | empty | `tls://host:4222` or `nats://host:4222`; empty means a node on its own; needs `Relay:RelayId` |
| `Relay:ClusterNatsCredsFile` | empty | a NATS credentials file; must exist |
| `Relay:ClusterOpenTimeoutMs` | 3000 | how long an open request may take, 100 to 30000 |

### 14.6 Known limits of this version

- **A node's session state is memory only.** A node that restarts loses its sessions and the servers' registrations on it; the servers
  register again (their helper reconnects within seconds), and clients with a failover list move on. Sessions last at most 60 seconds.
- **Subscriptions per server.** A node holds one NATS subscription for every registered server; with the 10,000 connections of the
  default limit that is 10,000 subscriptions, which NATS handles, but the 50,000-connection test (SMRS-06) must measure it.
- **A request answered by the wrong holder.** If S is registered on A with one allowed-client list and on B with another (a server
  that updated them on one relay only), the key may be allowed on one and not the other; the request goes to one holder and a
  refusal is final for that attempt. The server's helper sends every change to every relay (`RelayServerSet`), so this is a race of
  milliseconds. The client's next attempt asks again.
- **No presence of other nodes.** A node does not know which nodes are alive; NATS does, and a dead node's subscriptions disappear
  with its connection, so requests go to live holders.
- **Paired relays and federation (SMRS-02.5b, SMRS-03.3/03.4)** are separate: a cluster is the nodes of one operator; relays of
  different operators federate by the allowlist.

## 15. Media relay tunnel (`media-relay`, D-32)

Specified in full in **`TUNNEL.md`** beside this file; this section is the summary. The messages belong to version 1: they
complete the `media-relay` capability that section 5 already defines, and a relay that does not offer it never sends or
accepts them.

- **Off unless switched on twice:** by the relay's operator (`Relay:MediaRelay:Enabled` and the server IDs in
  `Relay:MediaRelay:Servers`; only then does the welcome of those servers list `media-relay` and does `/relay/tunnel` exist)
  and by the server's owner for that relay (the server's selected capabilities, section 5). Official relays keep it off.
- **Data connections:** each end of a tunnel opens its own WebSocket to `wss://<relay-id>/relay/tunnel` (same subprotocol
  and hello, its own upgrade limit). The device answers the hello with `client.tunnel` (signed like `client.connect`, over
  a transcript with the label `stratos-relay-tunnel-v1`); the relay sends the server `tunnel.open` (tunnel ID, device key,
  a one-time 32-byte join secret) on its signaling connection; the server answers `tunnel.refuse`, or opens a data
  connection and sends `server.join`. The relay sends both `tunnel.ready` and then only copies binary frames (at most
  64 KiB each) between them, with TCP back-pressure and no queue, until `tunnel.close` (`closed`, `idle`, `expired`,
  `quota`, `shutdown`).
- **End to end:** TLS 1.3 between the device and the server inside the tunnel, both sides with a short-lived P-256
  certificate endorsed by their Ed25519 identity key (an extension with OID `2.25.127703841717814020683740231967988577248`);
  the device checks the server against the key it pinned, the server checks the device against its own list. The relay
  never has a key; it can refuse service, and learns who, when and how much (`TUNNEL.md` section 10), not what.
- **Limits** (`Relay:MediaRelay:*`): tunnels in total, per server and per device key, new tunnels per server and minute,
  join timeout, idle timeout, lifetime, bytes per tunnel, per server and per relay per UTC day, optional rate caps.
- The server hands a tunnel to its HTTP stack as a **remote** connection: never the administration listener (D-37).
