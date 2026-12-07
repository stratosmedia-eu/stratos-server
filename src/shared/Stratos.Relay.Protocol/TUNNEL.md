<!-- SPDX-License-Identifier: MIT -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->
# Stratos relay protocol, version 1: the media relay tunnel

How a device reaches a Stratos server's HTTP port through a relay that offers the `media-relay` capability (D-23, D-32):
a **byte tunnel** through the relay, with **TLS 1.3 between the device and the server inside it**, so the relay carries
ciphertext only. Part of protocol version 1 (`stratos-relay.v1`); the main text is `PROTOCOL.md`, whose rules (envelope,
parser, size cap, proof of work, private relays, privacy) apply here unless this text says otherwise. Job P1 of the relay
stream proof of concept; the card behind it is RFED-05.

**Scope of the PoC:** one tunnel carries one TCP connection of one HTTP client. A small connect helper on the device
listens on `127.0.0.1:<port>` and opens a tunnel for each local connection, so any player (a Jellyfin app, VLC, Plezy, a
browser) works unchanged. The server hands each tunnel to its own HTTP stack as a remote connection. Hole punching (a
direct path) and many connections in one tunnel come later.

## 1. Goals and threat model

1. **The relay is never trusted** (D-32, `PROTOCOL.md` section 1). A relay that carries tunnels can read, change, drop,
   delay, replay, reorder, cut or redirect any byte it forwards. It must not be able to read the media or a credential,
   change anything without the change being detected, make a device talk to another server, or reach the server's HTTP
   port on its own. It can always refuse service.
2. **Off unless two people switch it on:** the relay's operator (section 6.1) and the server's owner for that relay
   (section 6.2). Stratos's official relays never offer it (D-32).
3. **Nothing new for players.** The server sees an ordinary HTTP/1.1 connection, so every route, every auth rule and the
   Jellyfin-compatible API work unchanged; the administration listener is never reachable through a tunnel (D-37).
4. **Simple first.** One WebSocket per tunnel end, TCP back-pressure as the flow control, the platform's TLS 1.3 for the
   encryption. No custom windowing, no custom cipher.

## 2. Overview

```
player ──TCP──▶ helper (127.0.0.1:8096)                                   server (SMS)
                  │  wss://<relay-id>/relay/tunnel                        │  signaling connection (/relay, registered)
                  │  hello ─ client.tunnel ──▶ relay ── tunnel.open ────────▶│
                  │                              │ ◀──── wss://<relay-id>/relay/tunnel: hello ─ server.join
                  │  ◀── tunnel.ready ───────────┼──── tunnel.ready ──────▶ │
                  │══ binary frames: TLS 1.3 (device ⇄ server), HTTP/1.1 inside ═│══▶ Kestrel (as a remote connection)
```

1. The device opens a **data connection** to the relay and asks for a tunnel to a server ID (`client.tunnel`, signed by
   the device key like `client.connect`).
2. The relay checks it, then tells the server over the server's existing **signaling connection** (`tunnel.open`, with a
   one-time join secret).
3. The server decides. When it accepts, it opens its own data connection to the relay and presents the join secret
   (`server.join`); when it declines, it says so (`tunnel.refuse`).
4. The relay pairs the two data connections (`tunnel.ready` to both) and from then on only copies binary frames between
   them, with its limits (section 5).
5. Inside, the device and the server run a TLS 1.3 handshake in which **both** present a certificate bound to their
   Ed25519 identity key (section 4). Only then does the server hand the decrypted stream to its HTTP stack.

## 3. Relay messages

### 3.1 Data connections

- **Path:** `wss://<relay-id>/relay/tunnel`, same subprotocol (`stratos-relay.v1`), same `relay.hello` (`PROTOCOL.md`
  3.1), same 2048-byte cap and parser rules while the connection speaks JSON. A relay with the media relay off has **no**
  `/relay/tunnel` endpoint (plain `404 Not Found`, like every unknown path).
- **Why a separate connection per tunnel end, not frames on the signaling connection:** the signaling connection is
  built for small, rare, rate-limited text messages (2048 bytes, 600 per minute, binary refused). Media on it would need
  a multiplexer with per-stream credit windows (head-of-line blocking otherwise), and a slow tunnel would hold up the
  server's signaling. A WebSocket per tunnel end gets flow control from TCP for free (section 5.2), keeps the signaling
  rules untouched, and lets the relay cut one tunnel without touching anything else. The cost is a TLS and WebSocket
  handshake per tunnel end (section 8 lists the round trips; the helper hides most of it with a spare tunnel, section 9).
- **Why a separate path:** the per-address upgrade limit of `/relay` (default 10 per minute) is right for signaling but
  far too low for tunnels: a player opens several connections at once, and every tunnel's server end comes from the same
  server address. `/relay/tunnel` has its own limit (section 5.1), and `/relay` keeps its own.
- **Two phases.** A data connection starts in the **control phase** (text frames, JSON, one message from the peer). After
  `tunnel.ready` it is in the **byte phase**: the peer sends binary frames only, and the relay sends binary frames, plus
  at most one final text message `tunnel.close` (3.7). A text frame from a peer in the byte phase, or a binary frame in
  the control phase, is `malformed` and ends the tunnel.

### 3.2 `client.tunnel` (device → relay, the answer to the hello on a data connection)

```json
{"v":1,"type":"client.tunnel","serverId":"019a3b4c-5d6e-7f80-9a1b-2c3d4e5f6a7b",
 "publicKey":"<43 chars: 32 bytes>","timestampMs":1793450000000,"signature":"<86 chars: 64 bytes>"}
```

The fields, the optional `pow` and `access`, and every check are those of `client.connect` (`PROTOCOL.md` 9.2, step 3),
with one difference: the signature is over the **tunnel transcript**, the connect transcript's layout with its own domain
label, so a tunnel request can never pass as a connect, a registration, or the other way round (`RelayTunnelTranscript`;
the transcript starts with `00 00 00 17`):

| # | Field | Bytes |
|---|---|---|
| 1 | Domain label `stratos-relay-tunnel-v1` | 23, ASCII |
| 2 | Relay ID | 1 to 253, ASCII |
| 3 | Nonce | 32 |
| 4 | Server ID the device asks for | 16, RFC 9562 byte order |
| 5 | Device public key | 32 |
| 6 | Timestamp | 8, signed big-endian milliseconds since the Unix epoch |

**After the signature**, in this order: the server is registered here, the operator offers the media relay to this server
(6.1), and the server allows the key (`server.clients`); a failure of any of these is `not_available`, one code for all
three (`PROTOCOL.md` 9.2: a stranger learns nothing about which relays a server uses or which carry its media). Then the
limits of section 5.1 (`limit_exceeded`). Then the relay creates the tunnel and sends `tunnel.open` to the server.

### 3.3 `tunnel.open` (relay → server, on the server's signaling connection)

```json
{"v":1,"type":"tunnel.open","tunnel":"<22 chars: 16 bytes>","clientKey":"<43 chars>","join":"<43 chars: 32 bytes>"}
```

| Field | Rule |
|---|---|
| `tunnel` | The tunnel ID: 16 random bytes, unpadded base64url, fresh per tunnel (like a session ID). |
| `clientKey` | The device key that signed `client.tunnel`. |
| `join` | The **join secret**: 32 bytes from a cryptographic random generator, used once, valid for the join timeout (5.1). |

The relay sends it only to a server whose welcome listed `media-relay`. A server that gets `tunnel.open` from a relay
whose welcome did not list it answers `unexpected_message` and closes (a broken or hostile relay); it registers again
with backoff as usual.

### 3.4 `tunnel.refuse` (server → relay, on the signaling connection)

```json
{"v":1,"type":"tunnel.refuse","tunnel":"<22 chars>"}
```

The server declines (6.2). The relay ends the tunnel; the device gets `not_available`. A refuse for a tunnel the relay no
longer has is dropped silently (a race, like a late `session.close`). It counts against the connection's message rate.

### 3.5 `server.join` (server → relay, the answer to the hello on a data connection)

```json
{"v":1,"type":"server.join","tunnel":"<22 chars>","join":"<43 chars>"}
```

Optional `access` for a private relay (`PROTOCOL.md` 12.2). The relay checks, cheapest first: the access proof on a
private relay (`access_refused`); forms (`malformed`); a tunnel with that ID waits for its server end and the join secret
matches, **compared in constant time** (`not_available` otherwise, without saying which). The secret is used up by the
first `server.join` that names its tunnel, whatever the result. A `server.join` needs **no proof of work**, even when the
hello asked for it: it is worthless without a 256-bit secret the relay handed out seconds earlier over the server's
authenticated signaling connection, and it costs the relay one comparison. No signature: the join secret already proves
that the joiner is the registered server's connection (or someone the server gave the secret to).

### 3.6 `tunnel.ready` (relay → both data connections)

```json
{"v":1,"type":"tunnel.ready","tunnel":"<22 chars>"}
```

Both ends are paired; the byte phase starts. The device then sends its TLS ClientHello (section 4).

### 3.7 `tunnel.close` (relay → a data connection, the last message)

```json
{"v":1,"type":"tunnel.close","tunnel":"<22 chars>","reason":"idle"}
```

| `reason` | Meaning | WebSocket close |
|---|---|---|
| `closed` | The other end closed its data connection (or the server's TLS ended). | 1000 |
| `idle` | No payload byte in either direction for the idle timeout (5.1). | 1000 |
| `expired` | The tunnel's lifetime ended. | 1000 |
| `quota` | A byte budget of the tunnel, the server or the relay is used up. | 1008 |
| `shutdown` | The relay stops. | 1001 |

A peer that ends a tunnel simply closes its data connection (1000); the relay passes it on to the other end as `closed`.
A tunnel that is ready does not depend on the server's signaling connection: it ends only by the rules above, so a
signaling reconnect (`replaced`, a relay hiccup) does not cut a running stream. A tunnel still waiting for its `server.join`
ends when the server's signaling connection ends.
A data connection that ends before `tunnel.ready` ends the tunnel as well; the other end gets `error` `not_available` if
it is still in the control phase.

## 4. End-to-end encryption

### 4.1 Choice: TLS 1.3 with identity-bound certificates

Inside the tunnel the device and the server run **TLS 1.3**, nothing older, with **both sides authenticated**:

- The **server** presents a short-lived, self-signed **ECDSA P-256** certificate whose public key its **Ed25519 identity
  key** (the key of `server.register` and of `ServerInfoDto.PublicKey`) has endorsed in an extension (4.2). The device
  checks the endorsement against the server key it **pinned** (4.4). TLS 1.3's CertificateVerify proves the server holds
  the P-256 private key; the endorsement proves the identity key chose that P-256 key. Together: only the holder of the
  pinned identity key can finish the handshake.
- The **device** presents a client certificate built the same way, endorsed by its **device key** (the key of
  `client.tunnel`). The server checks it against its own list of allowed device keys, and that it is the `clientKey` of
  `tunnel.open`. Without this, a hostile relay could open tunnels of its own and reach the server's HTTP port like any
  stranger on the internet; with it, only the devices the server allows ever reach Kestrel through a relay, and the
  relay's claim about which device is calling is checked, not believed.

Why a P-256 certificate and not the Ed25519 key in TLS directly: .NET's `SslStream` cannot use Ed25519 certificates on
Windows (SChannel) and `CertificateRequest` cannot create them; raw public keys in TLS (RFC 7250) are not available in
.NET either. The P-256 key lives **in memory only** on both sides (never on disk), so the identity keys stay where they
are and sign only the endorsement. Why not channel binding instead (sign the TLS exporter after the handshake): .NET does
not expose the TLS 1.3 exporter, and an extra signed message inside the stream would have to be read by the server before
it can hand the stream to Kestrel; an endorsed certificate needs no extra round trip and no extra message.

**Noise, compared.** A Noise handshake (for example `Noise_IK_25519_ChaChaPoly_BLAKE2s`, with the server's static key
pinned by the device) would be smaller, avoid X.509 entirely, hide the device's identity from a passive observer and
authenticate both sides in one round trip. Against it: Stratos would have to write or adopt a Noise library and its record
framing (the .NET options are small, little-maintained projects), keep it constant-time and audited, convert or endorse an
X25519 key next to each Ed25519 key, and handle long streams (rekeying) ourselves; TLS 1.3 from the platform (OpenSSL on
Linux and Android's Java stack, SChannel on Windows) is audited, hardware-accelerated, does key updates, and on the server
ends in a plain `Stream` the existing HTTP stack can take. **Choice: TLS 1.3 for version 1.** Noise stays the candidate for
clients that have no TLS library of their own inside a tunnel (the TV web client in a browser engine); it would come as
another inner protocol named by an optional field of `client.tunnel`, passed through to the server, without a change to the
relay. A server that does not know the field ignores it and expects TLS, so such a client fails closed.

### 4.2 Endorsement extension

Both certificates carry the same non-critical X.509 extension:

- **OID** `2.25.127703841717814020683740231967988577248` (a UUID OID, ITU-T X.667: no registration needed; the UUID is
  `6012dd82-d7ec-4aa5-8eb4-1ff081a4f3e0`).
- **Value** (`extnValue`): the DER encoding of an OCTET STRING of exactly 129 bytes:

| Offset | Bytes | Field |
|---|---|---|
| 0 | 1 | Format, `0x01` |
| 1 | 32 | The endorsing Ed25519 public key (server identity key, or device key) |
| 33 | 16 | Server ID, RFC 9562 byte order (in the device's certificate too: the server it was made for) |
| 49 | 8 | Not before, signed big-endian **seconds** since the Unix epoch |
| 57 | 8 | Not after, the same |
| 65 | 64 | Ed25519 signature over the endorsement transcript below |

**Endorsement transcript** (4-byte big-endian length before each field, as in `PROTOCOL.md` 4.2):

| # | Field | Bytes |
|---|---|---|
| 1 | Domain label `stratos-tunnel-server-cert-v1` (server) or `stratos-tunnel-device-cert-v1` (device) | 29, ASCII |
| 2 | Server ID | 16 |
| 3 | SHA-256 of the certificate's DER `SubjectPublicKeyInfo` | 32 |
| 4 | Not before (seconds) | 8 |
| 5 | Not after (seconds) | 8 |

The labels separate the two roles (a device endorsement never passes as a server's) and every other signature the same
keys make (registration, connect, tunnel request, JWTs: different labels and a binary start that no JWT has).
Non-critical, because some TLS stacks refuse a certificate with an unknown critical extension before the application's
own check runs; the certificate is self-signed, so no generic stack trusts it anyway.

**The certificate itself:** self-signed with its P-256 key (ECDSA with SHA-256), a random 16-byte serial, subject
`CN=stratos-tunnel`, `notBefore` and `notAfter` equal to the endorsed times. Validity at most **48 hours**; the server
makes a new one every 24 hours and at start (it may serve the old one until it expires); the helper makes one per server
at start and every 24 hours.

### 4.3 Handshake rules (both sides)

- TLS **1.3 only** (`SslProtocols.Tls13`), the platform's default TLS 1.3 cipher suites (all AEAD). No fallback to an
  older version, to plaintext, or to another tunnel mode, ever: a failed handshake ends the tunnel.
- **No 0-RTT** (early data can be replayed by the relay). Session resumption (PSK) is allowed, not required.
- ALPN: the device offers `http/1.1`; the server requires it. TLS 1.3 encrypts both certificates, so the relay sees neither.
- SNI picks **which of the server's HTTP ports** the tunnel stands for (P3): `jellyfin.tunnel.stratos.invalid` is the
  Jellyfin-compatible API (D-04, its own port), any other name (the device sends `tunnel.stratos.invalid`) the Stratos API
  on the media port. The name is in the ClientHello in clear, so the relay learns which of the two APIs a tunnel uses
  (section 10); it never names a host, and the certificate checks do not depend on it.
- The server requires a client certificate.

### 4.4 Checks

**The device checks the server's certificate** (in the validation callback; the platform's chain result is ignored,
because the certificate is self-signed on purpose):

1. Exactly one certificate; its key is ECDSA P-256.
2. The extension is present once and well formed (format `0x01`, 129 bytes).
3. The endorsing key equals the **pinned** server key, compared in constant time; the server ID equals the one the device
   asked the relay for.
4. The Ed25519 signature verifies over the server transcript, built from the certificate's own `SubjectPublicKeyInfo`.
5. `notBefore − 5 min ≤ now ≤ notAfter + 5 min`, and `notAfter − notBefore ≤ 7 days` (a longer endorsement is refused, so
   a stolen P-256 key is short-lived even if a server misbehaves).

**The server checks the device's certificate** the same way (steps 1, 2, 4, 5 with the device label), and then: the server
ID in it is its own; the endorsing key is on the server's **own** list of allowed device keys (not the relay's); and it
equals `clientKey` of `tunnel.open` (otherwise the relay lied: end the tunnel and log it at warning level with the tunnel
ID only, at most 20 lines a minute).

**Where the pinned server key comes from:** the device must have the server's identity key before it uses a relay. A
device that signed in on the home network has it from `GET /api/v1/system/info` (`publicKey`), or from an invite bundle
later (security.md, ".stratos invite bundles"). For the PoC the helper takes it as an argument or fetches it once over the
home network and keeps it (trust on first use, stated in its output). A relay never supplies it.

**Where the server's list of device keys comes from:** for the PoC, a list in the server's configuration file (the helper
prints its device key on first run). Registering a device key at sign-in, with proof of possession, is a later card (it
adds a key to `DeviceInfoDto`); the same list then also feeds `server.clients`.

### 4.5 What each rule protects against

| Attack by the relay (or anyone on its path) | Stopped by |
|---|---|
| Read the media, a token or a password | TLS 1.3 between the device and the server; the relay never has a key. |
| Change, insert, reorder or replay bytes | TLS records are authenticated and numbered; any change ends the TLS session. |
| Truncate a response | HTTP framing (`Content-Length`, chunked) and TLS `close_notify`; the player sees an error, not a short file. |
| Hand the device a tunnel to another server, or to itself | The server certificate must be endorsed by the pinned key for the requested server ID. |
| Open tunnels on its own to reach the server's HTTP port | The device certificate must be endorsed by a key on the server's own list. |
| Claim another device's key in `tunnel.open` | The server compares it with the key that endorsed the device certificate. |
| Downgrade to older TLS, plaintext or a weaker mode | TLS 1.3 only on both sides; no fallback exists. |
| Replay a captured handshake or early data | Fresh TLS 1.3 handshake randoms; no 0-RTT. |
| Reuse a server's endorsement elsewhere | It is useless without the P-256 private key, which never leaves the server's memory. |
| Make an identity key sign chosen bytes | The key signs only the fixed endorsement transcript of a key it made itself. |
| Join a tunnel it did not open, guess a join secret | 256-bit, single-use secret, valid for 10 seconds, compared in constant time. |

## 5. Flow control and limits

### 5.1 Relay limits

All under `Relay:MediaRelay:` (a relay's operator sets them; nothing may assume a relay is unlimited, D-06):

| Setting | Default | Counted | Past it |
|---|---|---|---|
| `Enabled` | `false` | the switch (6.1) | no `/relay/tunnel`, no `media-relay` in any welcome |
| `Servers` | empty | server IDs that may use it; `*` for every registered server | `not_available` |
| `MaxTunnels` | 256 | open tunnels on the relay | `limit_exceeded` |
| `MaxTunnelsPerServer` | 32 | open tunnels of one server | `limit_exceeded` |
| `MaxTunnelsPerClient` | 8 | open tunnels of one device key with one server | `limit_exceeded` |
| `TunnelsPerMinutePerServer` | 120 | new tunnels of a server, only from keys it allows | `limit_exceeded` |
| `UpgradesPerMinutePerAddress` | 120 | upgrades on `/relay/tunnel`, IPv6 per /64 | HTTP 429 before the upgrade |
| `JoinTimeoutSeconds` | 10 | from `tunnel.open` to `server.join` | device gets `not_available` |
| `IdleSeconds` | 120 | no payload byte either way; also a ping unanswered, or one send blocked, that long | `tunnel.close` `idle` |
| `MaxTunnelMinutes` | 360 | lifetime of one tunnel | `tunnel.close` `expired` |
| `MaxBytesPerTunnel` | 32 GiB | payload bytes, both directions | `tunnel.close` `quota` |
| `BytesPerDayPerServer` | 0 (no cap) | payload bytes of one server's tunnels per UTC day | `quota` / `limit_exceeded` |
| `BytesPerDay` | 50 GiB | payload bytes of all tunnels per UTC day | `quota` / `limit_exceeded` |
| `MbitPerSecondPerTunnel` | 0 (no cap) | token bucket per tunnel | the pump waits (back-pressure) |
| `MbitPerSecondTotal` | 0 (no cap) | one token bucket for the relay | the pump waits |

- Every data connection also counts against `Relay:MaxConnections`; the signaling limits of `PROTOCOL.md` 12.3 apply to
  `client.tunnel` (proof of work, private relays) exactly as to `client.connect`.
- A byte budget that runs out ends the open tunnels it covers (`quota`) and refuses new ones (`limit_exceeded`) until the
  next UTC day. The day counters live in memory: a restart resets them (a known limit; an operator with a hard traffic cap
  sets the budget below it).
- A **frame** in the byte phase is at most **64 KiB** of payload (`TunnelProtocol.MaxFrameBytes`, 65,536); the relay
  stops reading one byte past it and ends the tunnel (1009). Peers send frames of at most 16 KiB plus TLS overhead (one TLS
  record), never more than the cap. Frame boundaries carry no meaning: the relay may forward a frame as it came or not at
  all, never split or merge them on purpose, and the peers treat the bytes as one stream.
- Memory: about two 64 KiB buffers per tunnel plus the WebSocket state, so the default 256 tunnels need about 40 MB.

### 5.2 Back-pressure

The relay runs one **pump** per direction per tunnel: read one frame from one end into a fixed 64 KiB buffer, take the
tokens of the rate limits, write it to the other end, wait until the write completes, and only then read the next. There
is **no queue** in the relay: when one end reads slowly, the relay stops reading the other end, that end's TCP window
closes, and the sender's writes block. The same holds in the helper (local socket ⇄ TLS ⇄ WebSocket) and in the server
connector (Kestrel ⇄ TLS ⇄ WebSocket), so a paused player slows the server's response writes all the way back, and
Kestrel's own minimum-data-rate rules end a response that stalls too long. No credit messages are needed.

The signaling rule "a peer that takes no message for 10 seconds is dropped" (`PROTOCOL.md` 6) does **not** apply to data
connections: a paused player may hold a connection still for a while. `IdleSeconds` replaces it.

Data connections send WebSocket pings every 30 seconds in both directions, as signaling connections do; pings are not
payload and do not reset the idle timer.

## 6. Switches and trust

### 6.1 The relay's operator

The capability name is `media-relay` (`RelayCapabilities.MediaRelay`, already defined in `PROTOCOL.md` section 5). An
operator turns it on with `Relay:MediaRelay:Enabled=true` and names the servers in `Relay:MediaRelay:Servers` (server IDs,
or `*`). Only then does the relay map `/relay/tunnel` and list `media-relay` in the welcome of those servers (the welcome
already names "the capabilities this relay offers this server"). The default is off, and a relay that is on with an empty
`Servers` list carries nothing. The project's official relays run with it off (D-32); a build or signed-configuration
guard that makes this impossible on an official relay comes with RFED-05.4 and SMRS-06, not in the PoC. Groups (Stratos
IDs, networks, deny lists) are RFED-05.4.

### 6.2 The server's owner

A server uses a relay only when its owner put it in the server's relay list; a relay that is not in it never receives a
registration, so it can never send `tunnel.open`. For each listed relay the owner allows capabilities; the default for every
relay is `connection-help` only (`RelayServerSettings.AllowedCapabilities`, `RelayCapabilities.Select`). The server:

1. answers every `tunnel.open` from a relay for which `media-relay` is not in the **selected** set (announced ∩ allowed)
   with `tunnel.refuse`, and never opens a data connection to it;
2. refuses (`tunnel.refuse`) a `clientKey` that is not on its own list of allowed device keys;
3. refuses beyond its own limits: at most 32 open tunnels per relay and 8 per device key (configurable, lower than or
   equal to what it would accept directly);
4. checks the device certificate (4.4) before any byte reaches its HTTP stack, and ends the tunnel otherwise.

For the PoC the owner's switch is a setting in the server's configuration file (`AllowMediaRelay` for that relay); the
notice of D-32 (media passes through someone else's server, encrypted end to end; their bandwidth and availability; who
runs it) and its switch in the Server Manager are RFED-05.5.

**Transport to the relay.** The server's signaling and data connections use `wss://` with the certificate checked for
exactly the relay ID (`PROTOCOL.md` section 8). A relay with a self-signed certificate (a home relay without a domain) is
accepted only with a **certificate pin** in the server's configuration (SHA-256 of the relay certificate's
`SubjectPublicKeyInfo`). Plain `ws://` is allowed only with an explicit development setting, logged as a warning at start:
the tunnel content stays protected (section 4), but the signaling (server ID, device keys, join secrets) is then readable on
the path, and a join secret seen there lets an observer take the server end of a tunnel, which the device's check of the
server certificate then refuses (denial of service only). The relay identity key pinned in the federation directory
(RFED-04) replaces the certificate pin later.

## 7. The server's side: a tunnel is a remote connection

The server hands each tunnel, after the TLS handshake and its checks, to Kestrel as a connection of a **separate tunnel
endpoint** (a custom connection listener), never through a loopback socket (a loopback peer would count as the home
network). On that endpoint:

- `CallerOrigin` says **remote**, whatever any address says (D-37): the administration listener never receives a tunnel
  connection, and every admin route answers `404` there as on the media port of a stranger. A test proves it.
- The connection's remote address is never local, never a trusted proxy, and lets per-address rate limits count **per
  device key** (for example an address from the discard prefix `100::/64`, RFC 6666, whose low bits come from the device
  key). `X-Forwarded-*` headers from a tunnel are never trusted. Logs say "tunnel", never an address.
- The request scheme stays `http` (the player spoke plain HTTP to the helper on loopback, and absolute URLs such as HLS
  playlists must point back there), but the connection counts as **encrypted**: no redirect to HTTPS, no HSTS header.
- **Host check:** a tunnelled request whose `Host` is not `localhost`, `127.0.0.1` or `[::1]` (any port) gets `400`. This
  stops DNS rebinding: a web page that makes a browser on the device talk to the helper under its own host name cannot
  use the device's tunnel.
- Everything else (auth, profiles, stream tokens, the Jellyfin-compatible routes) is unchanged.

**How it is built (P3).** Kestrel cannot get an endpoint of its own in code without dropping the server's `urls`, so while
the connector is on, Kestrel's socket transport is wrapped (`TunnelTransportFactory`): every TCP listener also accepts the
tunnel connections offered to it. A tunnel for the Stratos API goes to the first listener that is neither the
administration port, the Jellyfin-compatible port nor an HTTPS port; a Jellyfin tunnel (4.3) to the Jellyfin-compatible
port's listener; neither ever to the administration port. The connection's local address is `100::` with that listener's
port (so the port-based route rules apply), its remote address `100::` plus 8 bytes of SHA-256 of the device key. A server
with no plain-HTTP listener for the target ends the tunnel (logged once per tunnel at warning level).

## 8. Latency

Setting up a tunnel costs, before the first HTTP byte: device ⇄ relay TLS, WebSocket upgrade and hello/answer (about 3
round trips), relay → server `tunnel.open` (half a round trip), server ⇄ relay TLS, upgrade, hello/join (about 3), then the
inner TLS 1.3 handshake device ⇄ server (1 round trip end to end). On a 30 ms path to the relay that is roughly 0.3 to 0.4 s.
The helper keeps **one spare tunnel** open and ready per server (it ends on `idle` like any other and is replaced), so the
first connection of a player usually starts at once.

## 9. The connect helper (device)

- Listens on **`127.0.0.1` and `[::1]` only**, never on another interface: any process that can reach the port uses the
  device's tunnel and key. On a shared desktop, another local user can still reach it (a known limit of the PoC; the
  server still asks every request for its own sign-in).
- One tunnel per accepted local connection (plus the spare). A tunnel that fails to open is retried with backoff (250 ms,
  doubling, at most 3 tries within about 5 s), then the local connection is closed so the player retries itself.
- Keeps the device's Ed25519 key in the client secure store (`device/identity`, security.md), never in a file of its own.
- Verifies the server per 4.4, and never sends a byte of the player's connection before the handshake succeeded.

## 10. What the relay can still learn (for LEG-04)

A relay that carries a tunnel sees, and the privacy review (LEG-04, `COMP-R2.md` section 2.1) lists:

- **Who talks to whom:** the server ID, the device's public key (stable, so a relay can link the device's tunnels over time,
  and across servers if the device uses one key for several; a per-server device key is decided in the client card), and
  the IP addresses of both ends of every data connection.
- **Which API:** the TLS server name says whether a tunnel is for the Stratos API or the Jellyfin-compatible one (4.3).
- **When and how much:** start and end of every tunnel, bytes in each direction, frame sizes and timing, and how many
  tunnels a device holds. From that a relay can tell browsing from streaming, estimate the bitrate and the length of what
  is watched, and, with effort, **recognise a known title** from the sequence of segment sizes (a known attack on
  encrypted streaming). The PoC adds no padding; padding or constant-rate sending is a later option with a bandwidth cost.
- **Not:** the media, file names, titles, requests, responses, tokens, passwords, cookies, either TLS certificate (TLS 1.3
  encrypts them), or the server's or device's private keys.

The relay **logs nothing per tunnel**: no keys, addresses, tunnel IDs or byte counts per tunnel; refusals by code at
debug level, as for signaling (`PROTOCOL.md` section 7). It keeps tunnels, join secrets and the day counters in memory only.
Metrics on localhost (SMRS-06) may show totals: open tunnels and bytes per minute for the whole relay.

## 11. Known limits of the PoC

- One TCP connection per tunnel; no multiplexing, no HTTP/2 inside.
- Desktop helper only (Linux and Windows). macOS needs TLS 1.3 in `SslStream`, which depends on the platform backend .NET 10
  uses there; P4 checks it. Android later (its Java TLS stack has TLS 1.3 from API 29).
- Device keys on the server come from its configuration file, the server key on the device from an argument or a first
  fetch at home (trust on first use).
- Day budgets reset when the relay restarts.
- No direct path: every byte goes through the relay. Hole punching (`PROTOCOL.md` 9) is the upgrade, not part of this.
- Windows: SChannel does not take `EphemeralKeySet` for these handshakes, so the tunnel certificates' P-256 keys (server and
  device) are re-imported through the user's key store, where they stay until the certificate is disposed; a crash leaves the
  key container behind. The key is good for 48 hours at most and only for impersonating the server to its pinned devices (or a
  device to its server). Each side keeps the previous certificate for one more renewal (its handshakes in flight) and then
  disposes it. Linux, the deployment target, keeps the key in memory only (SEC-AUDIT-POC L2).
- The relay cannot prove that it forwards rather than stores; it stores nothing readable, which is the point of section 4.

## 12. Work split

**Code locations.** Protocol additions (MIT, original): `src/shared/Stratos.Relay.Protocol/Tunnel/`. Relay (AGPL):
`src/smrs/Stratos.Relay/Tunnel/` (own folder, so it merges cleanly beside SMRS-03/05). Server (AGPL):
`src/sms/Stratos.MediaServer/RelayTunnel/`. Helper (GPL-3.0-only): `src/client-libs/Stratos.Client.Connect/` and a console
head; it may reference the MIT protocol package, never an AGPL project.

### P2 · Relay side and protocol messages

- Protocol package: the six messages of section 3 (records, readers, writers, source-generated JSON), `RelayTunnelTranscript`,
  the new constants (`TunnelProtocol`: frame cap, join timeout); `RelayServerConnection` passes `tunnel.open` to a handler and
  sends `tunnel.refuse`, and refuses `tunnel.open` from a relay whose welcome did not list `media-relay`. Two small
  protocol-level helpers for the tests and for P3/P4: `RelayTunnelClient` (data connection, `client.tunnel`, waits for
  `tunnel.ready`, returns a `Stream` over the binary frames, for example .NET 10's `WebSocketStream`) and
  `RelayTunnelJoiner` (data connection, `server.join`, returns the same).
- Relay: `Relay:MediaRelay:*` options and their checks at start; `media-relay` in the welcome per server (6.1);
  `/relay/tunnel` mapped only when on, with its own upgrade limit; tunnel registry in memory; join with a constant-time,
  single-use secret and the join timeout; the pumps of 5.2 with the budgets, rate buckets, idle and lifetime; `tunnel.close`;
  the lifecycle rule of 3.7; no payload ever logged or inspected.
- Tests: two in-process peers move a few MB both ways through the relay (bytes equal); back-pressure (a slow reader stalls
  the writer, the relay's memory stays flat); each budget, the idle timeout, the lifetime, the join timeout, a wrong or
  reused join secret, `tunnel.refuse`, a text frame in the byte phase, an over-cap frame; a relay with the switch off has no
  `/relay/tunnel` and lists no `media-relay`; a server not in `Servers` gets `not_available`.

**Done in P2 (2026-10-31, `reports/P2.md`).** The tunnel code lives in its own namespace and folders:
`Stratos.Relay.Protocol.Tunnel` (messages, `TunnelMessageReader`/`Writer`, `RelayTunnelTranscript`, `TunnelProtocol`,
`IRelayTunnelHandler`, `RelayTunnelClient`, `RelayTunnelJoiner`, `RelayTunnel` with its `Stream`) and `Stratos.Relay.Tunnel`.
`RelayServerConnection` takes an optional `IRelayTunnelHandler`, refuses what section 6.2 points 1 and 2 refuse, and offers
`SendAsync(TunnelRefuse)` and `JoinAsync(TunnelOpen, …)`; the server's own tunnel limits (6.2 point 3) are P3's.

### P3 · Server side

- Protocol package: the endorsement of section 4.2 (`TunnelCertificate`: make an endorsed P-256 certificate from a signing
  delegate; check one against an expected key or key list, server ID and clock), with test vectors; P4 reuses it.
- SMS: `Stratos:Relay` options (relay URL, relay ID from it, certificate pin or the development switch, `AllowMediaRelay`,
  allowed device keys, tunnel limits), off unless configured; a hosted service that registers through `RelayServerConnection`
  with the identity key, sends the device keys in `server.clients`, decides each `tunnel.open` (6.2), joins, runs the server
  TLS of 4.3 and the checks of 4.4, and hands the stream to Kestrel per section 7. Note for Windows: SChannel needs the
  ephemeral key in a form it accepts (export and re-import the certificate).
- Tests: a request through an in-process relay reaches a minimal endpoint; an admin route through a tunnel answers 404 and
  the admin listener never sees the connection; a device key not on the list is refused (both at `tunnel.open` and at the
  TLS check); a `clientKey` that differs from the certificate's key ends the tunnel; a foreign `Host` gets 400; a relay
  without `media-relay` in the selection gets `tunnel.refuse`.

**Done in P3 (2026-10-31, `reports/P3.md`).** `TunnelCertificate` (create and check, test vector in the protocol tests);
`RelayServerSettings.ConfigureSocket` (the relay certificate pin on signaling and data connections). SMS:
`src/sms/Stratos.MediaServer/RelayTunnel/`, settings `Stratos:Relay:` `Url`, `RelayId` (when the URL's host is not the
relay ID), `CertificatePin`, `AllowPlainWebSocket`, `AllowMediaRelay`, `DeviceKeys`, `AccessSecret`, `MaxTunnels` (32),
`MaxTunnelsPerDevice` (8), `HandshakeTimeoutSeconds` (10). Off unless `Url` is set; nothing of it is registered then.

### P4 · Connect helper

- `Stratos.Client.Connect` (library) and a console head: arguments relay URL, server ID, server key (or fetch once from a
  home-network address and keep it), local port (default 8096), certificate pin or development switch for the relay; the
  device key from the client secure store, printed with `key` for the server's configuration; the device certificate of
  4.2 (`TunnelCertificate.Create(TunnelCertificateRole.Device, …)` with a signing delegate), the checks of 4.4
  (`TunnelCertificate.Check(…, TunnelCertificateRole.Server, serverId, pinnedKey, now)`); TLS client with
  `ClientCertificateContext`, TLS 1.3, ALPN `http/1.1`, SNI per 4.3 (an option `--jellyfin` for the Jellyfin-compatible API);
  loopback-only listener, one tunnel per connection plus a spare, retries per section 9. In TLS 1.3 the server judges the
  device's certificate after the client's handshake has finished: a refusal shows as an error or an empty read, not as a
  failed `AuthenticateAsClientAsync`.
- Tests with an in-process relay and a fake server: bytes flow both ways; a server certificate endorsed by another key, for
  another server ID, expired, too long-lived, or without the extension is refused before any player byte is sent; TLS
  below 1.3 is refused; the listener is not reachable on a non-loopback address.

**Done in P4 (2026-10-31, `reports/P4.md`).** `src/client-libs/Stratos.Client.Connect` (GPL-3.0-only: `TunnelDialer`,
`LoopbackProxy`, `DeviceTunnelCertificate`, `ServerPins`, `HomeServerLookup`, `ConnectOptions`) and the console head
`src/client-libs/Stratos.Client.Connect.Cli` (`stratos-connect`: `key`, `pin`, `forget`, `run`). Protocol package: a
`RelayConnectSigner` constructor and a `RelayTunnelClient.OpenAsync` overload that take a public key and a signing delegate,
because the device identity of the clients is BouncyCastle (`DeviceIdentity.Sign`), not an NSec key. The device key stays in
the client secure store (`device/identity` of the app ID `eu.stratosmedia.connect`, `--app-id` to change); the pinned server
key is kept there too (`connect/server/<id>`). Notes from building it:

- .NET runs the certificate callback of `AuthenticateAsClientAsync` **after** its TLS 1.3 handshake has finished on the wire,
  so the device's own certificate (public values only: its key and the endorsement) reaches the server before the device has
  judged the server. A peer that fails the check gets no application byte (the dialer returns no stream), and the device
  certificate is useless to it (it cannot sign a TLS handshake without the P-256 key). The test server therefore sees a
  finished handshake from a device that then refuses it.
- The spare tunnel is replaced after 60 seconds idle (below the relay's idle time and Kestrel's keep-alive) and only while the
  helper was used in the last ten minutes, so an unused helper does not hold a tunnel for ever.
- Retries: 250 ms and 500 ms between three tries; a server that fails its checks is never retried.

### Open question for the owner (does not block the PoC)

D-32's bullet on relay protocols names **TURN** as the media relay's transport. This design uses a **WebSocket tunnel on
443** instead: a headless relay opens only 443 and the STUN port (D-32 itself), TURN needs its own ports and a UDP or TCP
allocation model that our TLS-over-TCP stream would only wrap, and every player works through the helper. Proposal: amend
D-32 so that the media relay's transport is this tunnel (version 1), with TURN or QUIC left open for a later version. The
main agent asks the owner; P2–P7 go ahead either way.
