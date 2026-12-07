# Stratos plugin protocol, version 1

How the Stratos server (the **host**) talks to an external plugin running in its own process (a **worker**). It is
gRPC over a Unix domain socket or a Windows named pipe, never over TCP (DECISIONS.md D-03). Any language with gRPC
can implement a worker: the contracts are the `.proto` files in
[`src/shared/Stratos.Plugin.Protocol/protos/stratos/plugin/v1/`](../../src/shared/Stratos.Plugin.Protocol/protos/stratos/plugin/v1/)
(MIT), and a worker is correct when it passes the conformance suite (below).

Status: OOP-01 defines the protocol. The supervisor that launches and watches workers is OOP-02; until then nothing in
the server starts a worker.

## 1. Launch

1. The host makes a folder only its own user can open, and an endpoint in it: `unix:<absolute path of a socket>`
   (Linux, macOS, Windows 10 1803+) or `npipe:<pipe name>` (Windows). A socket path is at most 103 UTF-8 bytes.
2. The host makes a new **launch token**: 32 random bytes, base64url without padding (43 characters).
3. The host starts the worker's program with an **empty environment** plus a short allowlist (`PATH`, `HOME`, `TMPDIR`,
   `TEMP`, `TMP`, `LANG`, `LC_ALL`, `SystemRoot`, `DOTNET_ROOT`: `WorkerProtocol.InheritedVariables`) and
   `STRATOS_PLUGIN_ENDPOINT` set to the endpoint. The server's own variables (connection strings, API keys) never reach
   a worker. It writes the token as the **first line of standard input** and closes standard input. The token is never
   on the command line or in the environment, where other processes could read it.
   On Windows the worker creates its pipe for the current user only, and the host connects with
   `PipeOptions.CurrentUserOnly`, so a pipe another user created first is never trusted with the token.
4. The worker reads both, listens on the endpoint with HTTP/2 (gRPC), and waits for the host. A worker that cannot read
   a valid endpoint or token exits with code 2 and says why on standard error.

## 2. Every call

- Every call carries the metadata `authorization: Bearer <launch token>`. A call without it, or with another token,
  fails `UNAUTHENTICATED`. The worker compares in constant time.
- Deadlines are the host's. A worker that runs past one is counted as failed by the host (circuit breaker, OOP-02).
- A host accepts messages of at most 1 MiB from a worker (`WorkerProtocol.MaxMessageBytes`, the channel's
  `MaxReceiveMessageSize`).
- The same rules hold for streaming calls, should a capability add one: a worker checks every kind of call.

## 3. Handshake

The first call, exactly once per launch: `PluginWorker.Handshake`.

| Host sends | Worker answers |
|---|---|
| `protocol_versions`: the major versions it speaks (this document is 1) | `protocol_version`: one of them, the newest it also speaks |
| `host_version`: the server's version (SemVer) | `plugin_id`, `plugin_version`: exactly as in the plugin's manifest |
| `offered`: the capabilities it can use, name and version | `capabilities`: the offered ones it implements, one version per name |

- No common protocol version: the call fails `FAILED_PRECONDITION`.
- Any call but the handshake before it, and a second handshake, fail `FAILED_PRECONDITION`.
- Unknown offered capabilities are simply left out of the answer.
- The host checks the answer (offered version, only offered capabilities matched by name and version, each name once,
  and **the identifier and version of the installed package's manifest**) and stops a worker that breaks a rule.

## 4. Capabilities

A capability is a named, versioned service beyond `PluginWorker`. The host calls only agreed ones; a call to a service
that was not agreed fails `FAILED_PRECONDITION`.

| Capability | Version | Service | Mirrors |
|---|---|---|---|
| `stratos.metadata.provider` | 1 | `MetadataProvider` (`ListProviders`, `GetMetadata`) | `IMetadataProvider` |
| `stratos.video.enricher` | 1 | `VideoMetadataEnricher` (`Enrich`) | `IVideoMetadataEnricher` |

Names are lowercase words separated by dots. A capability's version moves when its service changes in a way an old
peer cannot read; a host may offer several versions of one capability while plugins move (D-18). Adding a field or a
call does not change the version.

Values follow the Stratos conventions: durations in milliseconds, item kinds as their string keys (`movie`, `episode`),
enums with an `UNSPECIFIED` zero that is never a valid answer.

Everything a worker sends is untrusted. The host refuses an answer (and counts the call as failed) when it breaks
these limits (`MetadataMessages`):

- texts: no control characters (line breaks only in an overview); titles, genres and the like at most 500 characters,
  an overview at most 20,000;
- at most 50 genres, content ratings or external IDs, and 200 images; external IDs with lowercase provider keys;
- numbers in range: a rating between 0 and 10, no negative runtime, years 1 to 9999;
- images: a remote one is an `http` or `https` URL without user name or password; a local one is a relative path
  inside the root, without `..`;
- providers: a lowercase key, 1 to 50 item kinds, a priority between 1 and 1000 (the admin orders providers; a
  worker only suggests).

## 5. Health and shutdown

- `Ping` echoes its sequence number. A worker answers it at once, whatever else it is doing.
- `Shutdown` carries `grace_ms`. The worker answers, finishes or abandons its work, and exits within that time; after
  it the host ends the process.

## 6. Manifest

An external plugin's package carries a manifest (`Stratos.Plugin.Abstractions.Manifests.PluginManifest`; the package
format itself is ORB-01):

| Field | Meaning |
|---|---|
| descriptor | identifier, name, version, kind, media type (`PluginDescriptor`) |
| runs on | `server`, `worker`, or both: file work runs where the files are (D-17) |
| minimum host version | the oldest server it works with; the server hands each worker the newest version whose minimum it meets |
| maintainer contact | an e-mail address or an `https` URL for breaking-change notices (D-18) |
| settings schema | the plugin's settings as the language-neutral JSON settings schema (D-17), or none |
| price | reserved; every plugin is free in v1 (D-05), so a manifest with a price is refused |

The capabilities are not in the manifest (the worker declares them in the handshake), nor is the store the plugin came
from (the server records that at install, D-05).

## 7. Conformance

`tests/shared/Stratos.Plugin.Protocol.Conformance` holds the suite as an abstract xUnit class,
`WorkerConformanceContract`. It starts the worker as a real process for each test, over a real socket, and checks
sections 1 to 5: the token, the order of calls, version and capability negotiation, ping, shutdown, and (when agreed)
that every metadata provider gives answers a host can read.

- It runs in CI against the sample worker (`tests/shared/Stratos.Plugin.Protocol.SampleWorker`).
- For any other worker, in any language:

  ```sh
  STRATOS_CONFORMANCE_WORKER=/path/to/worker STRATOS_CONFORMANCE_WORKER_ARGS="--some arg" \
    dotnet test --project tests/shared/Stratos.Plugin.Protocol.Tests -- --filter-class "*ExternalWorkerConformanceTests"
  ```
