# Reaching Stratos from outside: reverse proxies

A reverse proxy takes HTTPS connections from the internet and passes them to Stratos on your network. This page
has a configuration for Caddy, nginx, Traefik, Nginx Proxy Manager, and Cloudflare Tunnel, plus the steps for
dynamic DNS. Pick one proxy; you do not need several.

## What gets proxied

When exposing Stratos for remote access, you proxy only the media and client ports. Give each service its own host name:

| Host name (example) | Port on the Stratos machine | Who uses it |
|---------------------|-----------------------------|-------------|
| `stratos.example.org` | **8790** (`Stratos:HttpPort`) | Stratos client apps (media browsing, playback, account settings, SignalR hub at `/hubs/stratos`) |
| `jellyfin.example.org` | **8096** (`Plugins:jellyfin_compat:HttpPort`) | Jellyfin client apps ([Jellyfin clients](jellyfin-clients.md)) |

Use two host names (two DNS names pointing at the same address), not one name with two paths: Jellyfin's TV apps
expect the API at the root of the address. **UDP 7359** (LAN discovery) is never proxied; it only works on the home
network.

Every configuration below does the same four things:

1. passes the client's address, scheme and host name in `X-Forwarded-For`, `X-Forwarded-Proto`, `X-Forwarded-Host`;
2. lets WebSocket upgrades through (SignalR on 8790);
3. does not buffer responses, so video starts without a delay;
4. does not time out an idle connection after a minute (a paused video, a quiet WebSocket).

Never forward 8790 or 8096 on your router directly: they are plain HTTP. Forward only the proxy's ports (443, and
80 for certificate renewal).

## Never proxy the admin listener

Stratos keeps server administration completely separate from the ports used for watching media (DECISIONS D-37):

- **The admin listener runs on its own port** (default **8791**, `Stratos:Admin:HttpPort`).
- **Never put a reverse proxy or public router forward in front of port 8791.**
- **Private addresses only:** By default, the admin listener binds only to loopback and private LAN addresses. It never listens on public interfaces.
- **Local origin enforcement:** Any request arriving at the admin port from outside the home network receives **404 Not Found** (not 403), revealing nothing about whether administrative endpoints exist.
- **Why proxies must not forward admin:** A public reverse proxy forwards requests from the internet to the local port, making outside callers appear local if proxy headers or trusted proxy lists are misconfigured.
- **The `/admin` path:** The built-in `/admin` web path is active only for the initial first-run setup wizard. Once the administrator creates their account and claims the server, the `/admin` wizard endpoints permanently shut off and return 404. Full administration is performed through the native Stratos Server Manager app (SSM) or a separate admin web container connected over the LAN.
- **How to administer remotely:** If you need to manage the server away from home, **use a secure VPN** such as WireGuard or Tailscale (with `TrustCgnatVpn` enabled) as explained in [admin-access.md](admin-access.md). Remote admin also requires all three security locks described in D-37 (config file opt-in, admin UI toggle, and 2FA). Never expose the admin listener directly or via a public reverse proxy.

## Step 1: tell Stratos about the proxy

Stratos believes the forwarding headers only from proxies you name ([security settings](security.md#behind-a-reverse-proxy)).
Without this, every client behind the proxy shares one sign-in limit, and the Jellyfin port reports `http://`
addresses.

```json
{
  "Stratos": {
    "Network": {
      "TrustedProxies": [ "127.0.0.1", "::1" ],
      "ExternalUrls": [ "https://stratos.example.org" ]
    }
  }
}
```

The same as environment variables (Docker, systemd):

```
Stratos__Network__TrustedProxies__0=127.0.0.1
Stratos__Network__TrustedProxies__1=::1
Stratos__Network__ExternalUrls__0=https://stratos.example.org
```

- **The proxy on the same machine:** `127.0.0.1` and `::1`, as above.
- **The proxy on another machine:** its LAN address, for example `192.168.1.2`.
- **The proxy in a Docker network, Stratos in another container:** that network, for example `172.18.0.0/16`
  (`docker network inspect <network>` shows its subnet). With `network_mode: host` it is `127.0.0.1` again.
- **Cloudflare Tunnel:** the address `cloudflared` connects from (usually `127.0.0.1`, see below).

Once a proxy on the same machine is listed, requests through it are never "from the server's own machine": the
first-run setup then asks for the setup code (it is in the server's log) even on that machine, unless you open
`http://localhost:8790` directly.

## Caddy

Caddy gets and renews the certificates by itself and sends all three `X-Forwarded-*` headers.

```caddy
stratos.example.org {
    reverse_proxy 127.0.0.1:8790 {
        flush_interval -1
    }
}

jellyfin.example.org {
    reverse_proxy 127.0.0.1:8096 {
        flush_interval -1
    }
}
```

- WebSockets need nothing extra. Do not add `header_up Connection` or `header_up Upgrade` lines: they break it.
- Caddy has no read timeout towards Stratos by default, so a paused stream is not cut.
- When **another** proxy or CDN sits in front of Caddy, list it in Caddy's global `trusted_proxies` option, or Caddy
  replaces the `X-Forwarded-For` it received with that proxy's address.

**Verified:** see [How these guides were checked](#how-these-guides-were-checked).

## nginx

```nginx
# /etc/nginx/conf.d/stratos.conf
map $http_upgrade $connection_upgrade {
    default upgrade;
    ''      close;
}

server {
    listen 443 ssl;
    listen [::]:443 ssl;
    http2 on;
    server_name stratos.example.org;

    ssl_certificate     /etc/letsencrypt/live/stratos.example.org/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/stratos.example.org/privkey.pem;

    client_max_body_size 0;

    location / {
        proxy_pass http://127.0.0.1:8790;
        proxy_http_version 1.1;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection $connection_upgrade;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header X-Forwarded-Host $host;
        proxy_buffering off;
        proxy_request_buffering off;
        proxy_read_timeout 1d;
        proxy_send_timeout 1d;
    }
}

server {
    listen 443 ssl;
    listen [::]:443 ssl;
    http2 on;
    server_name jellyfin.example.org;

    ssl_certificate     /etc/letsencrypt/live/jellyfin.example.org/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/jellyfin.example.org/privkey.pem;

    client_max_body_size 0;

    location / {
        proxy_pass http://127.0.0.1:8096;
        proxy_http_version 1.1;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection $connection_upgrade;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header X-Forwarded-Host $host;
        proxy_buffering off;
        proxy_request_buffering off;
        proxy_read_timeout 1d;
        proxy_send_timeout 1d;
    }
}
```

- **Set all three `X-Forwarded-*` lines.** nginx passes on whatever header it does not set itself, so a client
  could otherwise choose the scheme and host name Stratos sees. `$proxy_add_x_forwarded_for` appends the client's
  address to the value it received; Stratos walks that list from the right and stops at the first address that is
  not a trusted proxy, so a value a client wrote itself does not count.
- nginx before 1.25.1 has no `http2 on;`: write `listen 443 ssl http2;` instead.
- `$host` carries no port. When nginx listens on a port other than 443, write `X-Forwarded-Host $http_host` so the
  port reaches Stratos too.
- Certificates: `certbot --nginx -d stratos.example.org -d jellyfin.example.org`, or any other ACME client.
- `proxy_buffering off` matters: with buffering on, nginx writes video to temporary files and playback stalls.

**Verified:** see [How these guides were checked](#how-these-guides-were-checked).

## Traefik

Traefik sends the `X-Forwarded-*` headers and handles WebSockets by itself. Dynamic configuration (file provider):

```yaml
# dynamic/stratos.yml
http:
  routers:
    stratos:
      rule: "Host(`stratos.example.org`)"
      entryPoints: [websecure]
      service: stratos
      tls:
        certResolver: letsencrypt
    jellyfin:
      rule: "Host(`jellyfin.example.org`)"
      entryPoints: [websecure]
      service: jellyfin
      tls:
        certResolver: letsencrypt

  services:
    stratos:
      loadBalancer:
        servers:
          - url: "http://127.0.0.1:8790"
        responseForwarding:
          flushInterval: "-1"
    jellyfin:
      loadBalancer:
        servers:
          - url: "http://127.0.0.1:8096"
        responseForwarding:
          flushInterval: "-1"
```

Static configuration (the parts that matter here):

```yaml
# traefik.yml
entryPoints:
  web:
    address: ":80"
  websecure:
    address: ":443"
    transport:
      respondingTimeouts:
        readTimeout: 0s
certificatesResolvers:
  letsencrypt:
    acme:
      email: you@example.org
      storage: /letsencrypt/acme.json
      httpChallenge:
        entryPoint: web
providers:
  file:
    directory: /etc/traefik/dynamic
```

- Traefik 3 sets a 60-second `readTimeout` on entry points; `0s` turns it off so long uploads are not cut.
- Never attach the `buffering` middleware to these routers.
- Only when another proxy or CDN sits in front of Traefik: list it under the entry point's
  `forwardedHeaders.trustedIPs`. Without that, Traefik replaces the `X-Forwarded-*` headers it received, which is
  what you want when clients connect to Traefik directly.
- With Traefik in Docker and Stratos on the host, `127.0.0.1` is the container itself: use `network_mode: host`
  for Traefik, or point the services at the host's LAN address and trust the Docker network in Stratos.

**Verified:** see [How these guides were checked](#how-these-guides-were-checked).

## Nginx Proxy Manager

Create two **Proxy Hosts**:

| Field | Native API | Jellyfin-compatible API |
|-------|-----------|-------------------------|
| Domain Names | `stratos.example.org` | `jellyfin.example.org` |
| Scheme / Forward Hostname / Port | `http` / Stratos's address / `8790` | `http` / Stratos's address / `8096` |
| Cache Assets | off | off |
| Block Common Exploits | off | off |
| Websockets Support | **on** | **on** |
| SSL | a Let's Encrypt certificate, *Force SSL* | the same |

In the **Advanced** tab of both hosts:

```nginx
proxy_buffering off;
proxy_request_buffering off;
client_max_body_size 0;
proxy_read_timeout 1d;
proxy_send_timeout 1d;
```

- Nginx Proxy Manager sends `X-Forwarded-For` and `X-Forwarded-Proto` and passes the `Host` header, but sets no
  `X-Forwarded-Host`: Stratos uses the `Host` header, which is the right name. A client that adds its own
  `X-Forwarded-Host` gets that name back in the addresses Stratos reports to it, and nothing else changes.
- "Cache Assets" caches images and video segments by file extension; keep it off.
- Nginx Proxy Manager runs in Docker. "Stratos's address" is the host's LAN address (not `127.0.0.1`, which is the
  container), and Stratos must trust the address the requests arrive from: the Docker network of Nginx Proxy
  Manager (`172.17.0.0/16` for the default bridge, or the subnet of its own network), or the host's address when
  Stratos sees that one.

**Verified:** see [How these guides were checked](#how-these-guides-were-checked).

## Cloudflare Tunnel

`cloudflared` makes an outgoing connection to Cloudflare, so no port is opened on the router. In the Cloudflare
dashboard (Zero Trust → Networks → Tunnels) add two public host names, or use a configuration file:

```yaml
# /etc/cloudflared/config.yml
tunnel: <tunnel id>
credentials-file: /etc/cloudflared/<tunnel id>.json

ingress:
  - hostname: stratos.example.org
    service: http://127.0.0.1:8790
  - hostname: jellyfin.example.org
    service: http://127.0.0.1:8096
  - service: http_status:404
```

- `cloudflared` sends `X-Forwarded-For` (and `Cf-Connecting-Ip`) with the client's address, and
  `X-Forwarded-Proto: https`. Trust the address `cloudflared` connects from: `127.0.0.1` when it runs on the same
  machine or in Docker with host networking.
- **Video and Cloudflare's terms.** Cloudflare's terms for its CDN, which tunnel traffic passes through, say that
  outside the Enterprise plan video and other large files must be served through its paid products made for them
  (such as Stream), and that Cloudflare may limit or turn off an account that serves video through the plain CDN.
  Streaming your library through a free tunnel is therefore against those terms and can get the host name blocked.
  Use the tunnel for remote sign-in and metadata browsing if you like; for playback from outside, a proxy on your own
  connection (above) or a VPN such as Tailscale or WireGuard is the safe choice. Read the current terms yourself:
  <https://www.cloudflare.com/service-specific-terms-application-services/>.

**Verified:** see [How these guides were checked](#how-these-guides-were-checked).

## Dynamic DNS

Most home connections get a new public address now and then. Dynamic DNS keeps a host name pointing at it.

1. Get a name from a DNS provider that has an update API (many registrars do; free services such as DuckDNS or
   deSEC work too). Create `stratos.example.org` and `jellyfin.example.org`, or one name plus a CNAME for the other.
2. Keep the address current: the router's built-in dynamic DNS client (Fritz!Box, OpenWrt, UniFi, …), or
   `ddclient` / your provider's script on the Stratos machine.
3. On the router, forward TCP **443** and **80** to the machine that runs the proxy. 80 is only for the
   certificate (Let's Encrypt's HTTP challenge); Caddy and Traefik redirect it to HTTPS.
4. Set up one of the proxies above, then `Stratos:Network` (step 1).
5. Check from outside your network (a phone on mobile data): `https://stratos.example.org/api/v1/system/info` shows
   the server, with your `externalUrls` and without `localUrls`.

Behind carrier-grade NAT (your router's WAN address starts with `100.64.` to `100.127.`, or the provider says so),
port forwarding cannot work. Use Cloudflare Tunnel (mind the video terms) or a VPN instead.

## How these guides were checked

Each configuration was run once (2026-10-16) in a Linux container with host networking, listening on port 8443 instead of 443, in front of a Stratos
server built from this repository and started with `TrustedProxies=127.0.0.1`. The host names were the example
names above, resolved to `127.0.0.1` on the test machine, with a self-signed or internal certificate instead of
Let's Encrypt. Checked through the proxy: `GET /api/v1/system/info` on the native port; `/System/Info/Public` on the
Jellyfin port reporting `LocalAddress: https://jellyfin.example.org` (so the scheme and host name arrive);
`/api/v1/setup/status` reporting `codeRequired: true` (so the proxy is not taken for the server's own machine).
Not checked: a real ACME certificate, a WebSocket connection with a signed-in client, and long video playback.

| Guide | Result |
|-------|--------|
| Caddy | verified with Caddy 2.10.2 (`tls internal` instead of a public certificate) |
| nginx | verified with nginx 1.27 (Alpine image); the `[::]` lines were left out because the test machine has no IPv6 |
| Traefik | verified with Traefik 3.5 (`tls: {}` with its default certificate instead of the `letsencrypt` resolver) |
| Nginx Proxy Manager | partly: the Advanced-tab lines were checked in nginx 1.27 inside a server block like the one Nginx Proxy Manager generates; the Nginx Proxy Manager interface itself was not run |
| Cloudflare Tunnel | partly: `cloudflared` 2026.10.1 accepted the file (`tunnel ingress validate`) and routed both host names to the right port (`tunnel ingress rule`); a real tunnel needs a Cloudflare account and was not run, so the headers `cloudflared` sends were not seen |
| Dynamic DNS | not verified (needs a router and a DNS account) |
