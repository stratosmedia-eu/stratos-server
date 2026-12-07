# Security settings

These settings live in the `Stratos:Security` section (a configuration file, or environment variables such as
`Stratos__Security__AuthPermitPerMinute`). Every setting has a safe default; most servers change none of them.

| Setting | Default | What it does |
|---------|---------|--------------|
| `CorsAllowedOrigins` | empty | Web pages from these origins may call the API from a browser, for example `https://tv.example.org`. Empty means none: the admin web app is served by the server itself and does not need it. No wildcard, no path. |
| `RedirectToHttps` | `false` | Sends plain-HTTP requests to HTTPS. Has an effect only when an HTTPS address is configured. Off by default so that plain HTTP keeps working on your home network. The Jellyfin-compatible port is never redirected. |
| `AuthPermitPerMinute` | `20` | How many requests per minute one client address on your home network may make to the sign-in endpoints before the server answers `429 Too Many Requests` with a `Retry-After` header. |
| `RemoteAuthPermitPerMinute` | `10` | The same for a client outside your home network (or one the server cannot place). A value above `AuthPermitPerMinute` counts as that value. |
| `RemoteSignIn:SelectedAccountsOnly` | `false` | When `true`, only the accounts you tick ("may sign in from outside", `allowsRemoteSignIn` on the account) can sign in, refresh their sign-in, or use a Jellyfin app from outside your home network. At home every account always works. See [Remote sign-in for selected accounts](#remote-sign-in-for-selected-accounts). |
| `AllowRemoteSetup` | `false` | Lets the first-run setup be done from outside the home network. Only for a server without a home network, such as one in a data centre; see [First-run setup from outside](#first-run-setup-from-outside). |

## What the server always does

- Every response carries `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `X-Frame-Options: DENY`,
  `Content-Security-Policy: frame-ancestors 'none'` (no other site may show a page of the server in a frame) and
  `Cross-Origin-Opener-Policy: same-origin`.
- With `RedirectToHttps` on, responses on an HTTPS connection carry `Strict-Transport-Security` (180 days), except for `localhost` and loopback addresses, and not in Development. Without it there is no HSTS: a browser applies HSTS to every port of a host name, so it would also force the plain-HTTP ports (the Jellyfin-compatible port among them) onto HTTPS.
- A bad setting stops the start-up with a one-line message that names it.

## Repeated failed sign-ins

After 5 failed sign-ins to one account from one address (3 from an address outside your home network), or 20 from
anywhere, the next attempt has to wait: 1 second,
then 2, 4, and so on up to one minute per attempt. The server answers `429 Too Many Requests` with a `Retry-After`
header during the wait. There is no lockout: the right password always works once the wait is over, and the counters
fade 15 minutes after the last failure. A restart clears them.

## The home network

"At home" means the server's own machine, or a client with a private address (`10.x`, `172.16–31.x`, `192.168.x`),
a link-local one, a shared one (`100.64.0.0/10`: Tailscale, carrier-grade NAT) or an IPv6 unique-local one. Behind a
reverse proxy listed in `Stratos:Network:TrustedProxies` the real client's address decides; a proxy that names no
client, or a forwarding header from a peer that is not listed, makes the caller unknown, and unknown counts as outside.

## Remote sign-in for selected accounts

With `Stratos:Security:RemoteSignIn:SelectedAccountsOnly=true`, an account that is not ticked:

- signs in only at home; from outside, a right password gets the same answer as a wrong one (so a guesser outside learns
  nothing), and the server's log says `A correct sign-in from … was refused`;
- cannot refresh its sign-in from outside; the app is asked to sign in again, and its sign-in still works once it is
  back home;
- cannot use a Jellyfin app's sign-in from outside.

An access token already issued at home keeps working outside for the rest of its 15 minutes. Tick an account with
`PUT /api/v1/accounts/{id}` (`"allowsRemoteSignIn": true`); new and existing accounts are not ticked. The setting is
off by default, and then every account can sign in from anywhere.

## First-run setup from outside

A server that waits for its setup answers a caller outside the home network with `403` (`setup.remoteCaller`), with
or without the setup code: a server exposed to the internet before it is claimed must not be claimed by someone
else. Set it up at home, or from your computer over an SSH tunnel to the server's machine
(`ssh -L 8790:127.0.0.1:8790 you@server`, then open `http://127.0.0.1:8790/admin`). For a server in a data centre, which
has no home network, `Stratos:Security:AllowRemoteSetup=true` lets the setup run with the setup code; switch it off
again afterwards.

## Passwords on a test server

A new password needs 14 to 128 characters with a lower-case letter, an upper-case letter, a digit and a special
character, and must not be a common one. For a server that only you and your family use to try things out, the
setting `Stratos:RelaxedPasswordsForTesting=true` (environment: `Stratos__RelaxedPasswordsForTesting=true`) checks the
length only, from 4 characters. The server warns in its log at every start while it is on. Never switch it on for a
server that can be reached from the internet. Switching it off later does not affect passwords already set; they are
checked again only when they are changed.

On such a test server, `Stratos:TestAccounts` lists accounts the server creates at every start when they are missing,
so that a test database that is deleted keeps its test users (environment: `Stratos__TestAccounts__0__Email`,
`Stratos__TestAccounts__0__Password`, optionally `__ProfileName` and `__ServerAdmin=true`). An entry with
`ServerAdmin` completes the first-run setup on an empty database; the others become household accounts. Existing
accounts are never changed. The setting is refused unless `RelaxedPasswordsForTesting` is on too, and the server warns at
every start while it is set. Its passwords are test values: never use a password you use anywhere else.

## Behind a reverse proxy

A reverse proxy (Caddy, nginx, Traefik, …) connects to Stratos itself and tells it the real client in a header. Anyone
can send such a header, so Stratos believes it **only from the proxies you name**. These settings live in the
`Stratos:Network` section (environment: `Stratos__Network__TrustedProxies__0=127.0.0.1`):

| Setting | Default | What it does |
|---------|---------|--------------|
| `TrustedProxies` | empty | Addresses (`127.0.0.1`, `::1`, `192.168.1.2`) or networks (`172.18.0.0/16`) of your proxies. Empty trusts no one, **the server's own machine included**: a proxy on the same machine has to be listed as `127.0.0.1` (and `::1` if it connects over IPv6). A network must be written without host bits (`10.0.0.0/8`, not `10.0.0.1/8`). |
| `ForwardedHeader` | `XForwarded` | Which header your proxy sends: `XForwarded` (`X-Forwarded-For`, `-Proto`, `-Host`: Caddy, nginx, Traefik, Nginx Proxy Manager, Cloudflare Tunnel) or `Forwarded` (the standard header of RFC 7239). The other kind is ignored, because a proxy passes on headers it does not set itself. |
| `ExternalUrls` | empty | The addresses you reach the server at from outside, for example `https://media.example.org`. Clients try the server's home-network addresses first and these after them. |

For a request from a listed proxy, Stratos takes the client's address from the header (walking back past further
listed proxies, so a value the client wrote itself never counts), and the scheme and host name the client used. From
then on:

- **The sign-in limit** (`AuthPermitPerMinute`) counts each real client apart. Without a trusted proxy, everyone
  behind a proxy on the same machine shares one limit.
- **The first-run setup** never treats a request from a listed proxy as "the server's own machine", even when the
  proxy runs on it: callers at home need the setup code, and a proxy that sends no header is refused (unknown caller). A caller on the server's machine that
  connects to Stratos directly (not through the proxy) still needs none.
- **The Jellyfin-compatible port** reports the address the client used (`https://jellyfin.example.org`) in
  `/System/Info/Public`, unless `Plugins:jellyfin_compat:PublishedUrl` is set, which always wins.
- **`/api/v1/system/info`** lists `externalUrls`, and the server's home-network addresses (`localUrls`) only to a
  caller on the home network (private, link-local, Tailscale/CGNAT `100.64.0.0/10`, or IPv6 unique-local addresses).

A request that carries `X-Forwarded-For` or `Forwarded` from a peer that is **not** listed keeps its connection's
address: such a header is ignored, the caller counts as neither local nor on the home network, and the sign-in limit
counts it by its connection's address. A proxy that does not send the header makes all its clients share one limit
(and the server cannot tell them apart).

## Outbound connections and HTTP proxies

Stratos Media Server initiates outbound connections only when strictly necessary, and only to services you enable:

- **No telemetry, no tracking:** In accordance with project policy (DECISIONS.md D-25), the server contains no analytics, no tracking pixels, and no background telemetry. It never phones home.
- **Enabled services only:** The server contacts outside services only when an administrator configures or enables them: metadata providers (such as TMDb, MusicBrainz, or LRCLIB), the Orbit relay and public server directory, or OIDC authentication providers. Future features that fetch remote content (RSS feeds, webhooks, or remote image downloads) follow the same rule.

### The outbound guard (SSRF protection)

Every outbound HTTP request made by the server passes through an internal guard (`GuardedHttp`, `GuardedConnect`, `OutboundAddressPolicy`) designed to prevent Server-Side Request Forgery (SSRF) and local network enumeration:

1. **DNS pinning against rebinding:** Hostnames are resolved once by `GuardedConnect`. The socket connects directly to the validated IP address and the hostname is never re-resolved for that connection, preventing DNS rebinding attacks where an external domain alternates between a public and private IP.
2. **Redirect inspection:** The HTTP client does not use automatic redirects (`AllowAutoRedirect = false`). Instead, `GuardedHttp.SendAsync` inspects every redirect hop (up to a maximum of 5 hops). Each hop is re-validated against the address policy, downgrade from HTTPS to HTTP is rejected, and sensitive headers (such as `Authorization` or API keys) are stripped when redirecting to another origin.
3. **Refused address ranges:** By default, the server allows connections only to globally routable public internet addresses (`OutboundAddressPolicy.Public`). It strictly refuses:
   - **Loopback:** `127.0.0.0/8` and `::1`.
   - **Local host:** `0.0.0.0/8` and `::`.
   - **Cloud metadata endpoints:** `169.254.0.0/16` (IPv4 link-local) and `fd00:ec2::254` (IPv6 ULA). This stops requests from reaching cloud instance metadata endpoints (such as `169.254.169.254`) that expose host credentials or IAM tokens.
   - **Private local networks (RFC 1918 & IPv6 ULA):** `10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, and `fc00::/7` (unless explicitly configured with a policy allowing private networks for a local provider).
   - **Carrier-Grade NAT:** `100.64.0.0/10` (used by ISPs and overlay VPN networks such as Tailscale).
   - **Multicast, broadcast, and reserved:** `224.0.0.0/4`, `255.255.255.255`, and the reserved block `240.0.0.0/4`.
   - **Special-purpose and benchmark blocks:** `192.0.0.0/24`, `192.88.99.0/24` (deprecated 6to4 relay anycast), and `198.18.0.0/15` (benchmarking).
   - **Documentation ranges:** `192.0.2.0/24`, `198.51.100.0/24`, `203.0.113.0/24`, `2001:db8::/32`, and `3fff::/20`.
   - **IPv6 transition & non-global unicast:** Any IPv6 outside global unicast `2000::/3` (link-local `fe80::/10`, site-local `fec0::/10`, multicast `ff00::/8`), as well as Teredo (`2001::/32`), benchmarking (`2001:2::/48`), and ORCHID (`2001:10::/28`).
   - **IPv6 embedded IPv4:** IPv4-mapped IPv6 (`::ffff:0:0/96`), NAT64 (`64:ff9b::/96`), and 6to4 (`2002::/16`) have their embedded IPv4 address extracted and evaluated against the IPv4 rules, preventing IPv6 encapsulation from bypassing IPv4 blocks.

### Outbound HTTP proxies are not used

The guarded HTTP handler explicitly disables HTTP proxies (`UseProxy = false`). When a client connects through an HTTP forward proxy, the proxy—rather than the local application—resolves and connects to the target host. Because the outbound guard cannot inspect or control the final IP address reached by a proxy, allowing an HTTP proxy would bypass the SSRF defences.

**What this means for proxy-only environments:**
A server hosted in an environment that has no direct outbound internet route and relies solely on an HTTP/HTTPS forward proxy (e.g. via `HTTP_PROXY` or `HTTPS_PROXY` environment variables) **cannot contact outside services or fetch metadata**. Outbound requests will attempt direct TCP connections to public addresses and fail.

To allow Stratos to fetch metadata in restricted network environments, outbound traffic must be routed transparently at the network or firewall layer (for example, via transparent NAT or VPN routing rather than an application-layer HTTP forward proxy).

## The API description

`/openapi/v1.json` describes the public, open-source API and nothing about your server, so it is served without a
sign-in. Keeping it private would hide nothing an attacker cannot read in the source.

## Hosting other people

If you give access to people outside your household, read [You host friends: your duties](you-host-friends.md) and keep a [records of processing](records-of-processing.md). This is general information, not legal advice.
