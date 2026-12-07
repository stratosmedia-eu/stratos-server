# Build a Stratos plugin worker

This guide builds and verifies the .NET worker sample from the Stratos template. A worker is a separate process that
speaks the language-neutral [plugin protocol](protocol.md). The current server does not launch or install external
workers yet: the supervisor is tracked by OOP-02. You can build a worker and load it in the protocol conformance
harness today.

## What you need

- .NET 10 SDK, including the ASP.NET Core shared framework.
- Python 3.11 or newer if you want to package the published output.
- A `Stratos.Plugin.Worker` version that is available from NuGet or from your local package feed. The SDK has not
  been published by this source change; do not use a version that is not available to your restore source.
- The Stratos source checkout if you want to run the conformance suite locally.

## Create and build the sample

Install the template from the Stratos checkout, then generate a worker. Replace `<stratos-checkout>` with the path to
the repository and `<available-sdk-version>` with a version your NuGet sources can restore.

```sh
dotnet new install <stratos-checkout>/templates/stratos-plugin-template
dotnet new stratos-worker -n MyWorker --workerSdkVersion <available-sdk-version>
cd MyWorker
dotnet build
dotnet publish -c Release --self-contained false -o publish
```

The generated project targets `net10.0`. The sample implements `IMetadataProvider` for movies and an
`IVideoMetadataEnricher`; both are in `Program.cs`. Replace the sample behavior with your implementation. Set the
`WorkerDefinition` plugin ID and version to the same values used in your package manifest. Provider names must be
unique, each advertised item kind must be supported, and a worker must register at least one provider or enricher.

## Run the conformance suite

The suite starts the worker as a real process and checks its launch handshake, authentication, capability negotiation,
ping, shutdown, and metadata behavior. It is the supported way to load and exercise a worker until the server supervisor
is available.

From the Stratos checkout, point the test process at the published executable. On Windows, use the `.exe` path. Set
`STRATOS_CONFORMANCE_WORKER_ARGS` only when your executable needs arguments.

```sh
export STRATOS_CONFORMANCE_WORKER="$PWD/MyWorker/publish/MyWorker"
export STRATOS_CONFORMANCE_WORKER_ARGS=""
dotnet test tests/shared/Stratos.Plugin.Protocol.Tests -- --filter-class '*ExternalWorkerConformanceTests*'
```

For a generated project in another directory, use its absolute published-executable path instead. The template's
manual workflow also builds the generated project and runs this same suite; it needs the `STRATOS_REPO_READ_TOKEN`
secret with read access to the Stratos repository and a `stratosRef` input.

## Package the worker

The template's `scripts/package.py` creates an unsigned Orbit v1 ZIP from the publish directory. Run it from the
template directory; choose the plugin ID, semantic version, minimum server version, maintainer contact, and SPDX
licenses that accurately describe all shipped code and dependencies.

```sh
python3 scripts/package.py \
  /path/to/MyWorker/publish \
  /path/to/output/MyWorker.orbit \
  --id my_worker \
  --name "My Worker" \
  --version 1.0.0 \
  --min-server-version 1.0.0 \
  --contact https://example.org/contact \
  --license MIT
```

Repeat `--license` for every applicable license. Include the corresponding license texts and third-party notices in
the published payload. The packager hashes each payload file and writes `stratos-package.json`; it refuses unsafe
paths, links, collisions, excessive payloads, and output placed inside the publish directory. It does not sign a
catalog or publish the archive. See the [Orbit package format](orbit-format.md) for the package and catalog checks.

## Permissions, process lifecycle, and licensing

The sample makes no network or media-file requests. The current packager writes an empty `permissions` list. Orbit
manifests have a place for plain-language permission declarations, but host-enforced plugin permissions and resource
limits are not implemented yet (OOP-03). A declaration is not a sandbox: do not treat a worker as isolated from the
machine beyond the process boundary and supplied local endpoint. The supervisor is also not implemented yet (OOP-02),
so Stratos does not currently launch, restart, quarantine, or install this worker.

The accepted v1 design requires restarting SMS to enable or disable a plugin once plugin management is available.
That is a planned lifecycle rule, not a feature provided by this SDK. The worker itself reads
`STRATOS_PLUGIN_ENDPOINT` from its environment and the one-time launch token from the first standard-input line; it
must never put the token in an argument, environment variable, manifest, or log. Diagnostics belong on standard error.
See the [protocol launch contract](protocol.md#1-launch).

The template and worker SDK are MIT licensed. Check the licenses of every dependency you ship and include their
notices. Stratos's upstream reuse rules still apply: do not copy upstream implementation code into the MIT SDK,
Abstractions, or protocol packages. The template itself is an original MIT example and references the public worker
package only.
