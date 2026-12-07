# First-run setup

A new Stratos server has no accounts. Until its first admin account exists, the server accepts one setup call
that creates it, and nothing else of the server needs a sign-in yet. This page says who may make that call.

## Two ways in

- **From the server's own machine** (a browser or Stratos Server Manager running there): nothing more is needed.
- **From any other machine on your home network**: you need the **setup code**. The server writes it to its log at every start while
  it has no account, and to the file `setup-code.txt` in its data directory:

  ```text
  This server has no admin account yet. … From another machine you need the setup code ABCD-EFGH-JKLM. It is valid for 30 minutes (until 18:30 UTC); restart the server for a new one. …
  ```

  With Docker, read it with `docker logs <container>` or from the mounted data folder. Upper or lower case, with
  or without the dashes: all are accepted.

- **From outside your home network**: not at all. The server answers `403` (`setup.remoteCaller`), with or without
  the code, so that a server reachable from the internet cannot be claimed by someone else. Use an SSH tunnel to the
  server's machine, or, for a server in a data centre, `Stratos:Security:AllowRemoteSetup`
  ([security settings](security.md#first-run-setup-from-outside)).

**The code works for 30 minutes.** Every start of the server creates a new code and the earlier one stops
working, so to get another one, restart the server (`docker restart <container>`). The file says until when the
code is valid and is readable only by the account that runs the server. When the setup is done the code is
deleted and the setup API disappears: both calls answer `404`, like any address that does not exist.

After the 30 minutes a caller from another machine is told that the code has expired (`setup.codeExpired`); a
caller on the server's own machine can still finish the setup.

A server in a container always sees the caller as "another machine", also when the browser runs on the Docker
host, so a container install always needs the code.

## Set up with your phone: the QR code

Under the setup-code line the log also shows a **QR code**, drawn with block characters, while the server has no
account. Scan it with a phone: with Stratos Server Manager installed the setup opens there; otherwise the phone's
browser opens a page of the server that offers the app and the setup in the browser. The text code and
`setup-code.txt` stay as they are; the QR code is a shortcut, not a second way in.

### What it contains

One link, version 1:

```text
https://media.example.org/setup#v=1&server=<server ID>&key=<public key>&code=<setup code>
```

- **The address** of the server, so a phone without the app still lands on the server.
- **The server ID and its public key** (Ed25519, the one of [server identity](server-identity.md)). The app checks
  the key the server shows against the key in the link **before it sends the code anywhere**, so a device that
  pretends to be your server on the network gets nothing.
- **The setup code**, without dashes.

Everything after `#` is the URL's *fragment*: a browser never sends it to a server or a proxy, so the ID, the key and
the code reach no request, no access log of a reverse proxy, and no `Referer`.

### Which address

1. `Stratos:PublicUrl`, when set: the address phones reach the server at, for example `https://media.example.org`
   behind a reverse proxy. Use it whenever the server runs in a container with its own network or behind a proxy;
   only you know that address. An `http` or `https` address with an optional path, without user name, query or
   fragment; the server refuses to start with one it cannot use.
2. Otherwise the first home-network address of the server's machine (the same choice discovery makes), for example
   `http://192.168.1.20:8790`.
3. Otherwise no QR code, and a log line that says why. Set `Stratos:PublicUrl`, or type the code.

**Plain http on the home network.** In case 2 the link is `http://`, so the app sends the code to the server
unencrypted over your home network. That is exactly what happens when you type the code into the app or the browser
wizard on another machine; the QR code adds no new exposure. On plain http, anyone on your home network who can see or
redirect that traffic can read the code and claim the server first. Set `Stratos:PublicUrl` to an `https://` address
to avoid this. (The key in the link does not protect the code yet: it becomes a real check only when the app verifies
a signature over a fresh challenge and the code is bound to that key, planned with SSM-02.)

### A photo of the QR code is the code

Anyone who scans the QR code, or a photo or screenshot of it, holds the setup code. Treat it like the code itself:
**it works until the setup is done or its 30 minutes have passed**, whichever comes first, and not after a restart
of the server (every start makes a new code and a new QR code). Don't post a screenshot of the log while the server
is waiting for its setup.

### The setup page

The link opens `/setup` on the server's media port. The page:

- exists only while the server has no account; afterwards it answers the same plain `404 Not Found` as any address
  that does not exist. It is never on the administration port or the Jellyfin-compatible port;
- offers **Open in Stratos Server Manager** (a `stratos://setup` link; on Android an intent link instead when the store
  link below is on) and,
  when the server serves the web wizard, **Set up in this browser** with the setup code shown for typing it there;
- reads the fragment with its own small script and removes it from the address bar and the back history at once. The
  browser's own history list and the scanner app may still hold the link until the code expires.
  After a reload the page says the link is not complete: scan again;
- loads nothing from anywhere else (one inline style and one inline script, allowed by hash in a strict
  Content-Security-Policy), sends no `Referer`, is never cached, and sets no cookie;
- for a phone outside the home network, while remote setup is off, only says that the setup works from the home
  network (the setup API refuses that phone anyway).

The store link to Stratos Server Manager is **off until the apps are published**: `Stratos:Setup:StoreLinksEnabled`
(default `false`). When it is on, the page also shows "Get Stratos Server Manager", and on Android the app button
falls back to the store page when the app is not installed. The page never loads anything from the store; the link is
followed only when you tap it.

**For app developers:** the app must handle both forms on Android. The app link is `stratos://setup?address=<URL-encoded address>#v=1&server=…&key=…&code=…`;
the Android intent link carries the same address in its data and the fragment (`v=1&server=…&key=…&code=…`) in the
string extra `eu.stratosmedia.setup`. Rebuild `<address>/setup#<fragment>` and read it with
`Stratos.Sdk.Server.SetupLink.TryParse`.

## What the wizard asks

Time zone (an IANA name such as `Europe/Zagreb`), 12- or 24-hour clock, date order, the server's default language,
your own language, then the admin's e-mail address and password (14 to 128 characters with a lower-case letter,
an upper-case letter, a digit, and a special character; common passwords are refused). The wizard shows the
server's clock next to your device's and warns when they differ. It never changes the server's clock.

The first account is the server admin. It is a household account with no stream limit.

## Behind a reverse proxy

A request counts as "from the server's own machine" only when it arrives on the loopback address, **does not come
from a trusted proxy** (`Stratos:Network:TrustedProxies`, see [security settings](security.md#behind-a-reverse-proxy)),
and carries no `X-Forwarded-For` or `Forwarded` header. List your proxy there: then every request through it needs
the setup code, and a request through it that names no client is refused like one from outside.

Without that setting, a proxy on the same machine that adds neither header makes every visitor look local, and a
visitor could then claim a server that is not set up yet without the code. So: list the proxy, or finish the setup
before you publish the server through it.

## The API

| Call | Answer |
|------|--------|
| `GET /api/v1/system/info` | carries `"setupRequired": true` while the server has no account; the field is absent afterwards |
| `GET /api/v1/setup/status` | `codeRequired` (for this caller), `serverTime` (UTC), `codeExpiresAt` (UTC) |
| `POST /api/v1/setup/admin` | `201` with the new account and profile identifiers; `403` (`setup.codeInvalid`) without the right code, or (`setup.codeExpired`) after its 30 minutes; `400` with the code of the answer that was refused |

Once the server has its admin account, the two `/setup` calls and the `/setup` page answer `404`.

Callers from other machines are limited to `AuthPermitPerMinute` requests per minute ([security settings](security.md)).

## Starting over

Stopping the server and deleting its data directory (or its database) gives a new, unclaimed server with a new
code. There is no "reset the admin password" call; that is planned as a command on the server itself.
