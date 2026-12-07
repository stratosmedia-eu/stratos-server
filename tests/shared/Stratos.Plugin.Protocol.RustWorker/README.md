# Rust sample worker (OOP-05)

A minimal Stratos plugin worker written in Rust with tonic. It speaks the launch, handshake, ping and shutdown rules of
[`docs/plugins/protocol.md`](../../../docs/plugins/protocol.md) and implements no capability (a valid worker; the
conformance suite skips the metadata check for it). The `.proto` files are the shared contract in
`src/shared/Stratos.Plugin.Protocol/protos`; `protoc` comes from the `protoc-bin-vendored` crate. Unix sockets only (Linux, macOS).

Run the conformance suite against it, from the repository root:

```sh
cargo build --release --manifest-path tests/shared/Stratos.Plugin.Protocol.RustWorker/Cargo.toml
STRATOS_CONFORMANCE_WORKER=$PWD/tests/shared/Stratos.Plugin.Protocol.RustWorker/target/release/stratos-sample-worker-rust \
  dotnet test --project tests/shared/Stratos.Plugin.Protocol.Tests -- --filter-class "*ExternalWorkerConformanceTests"
```

Result on 2026-10-22: 10 tests, 9 passed, 1 skipped (`MetadataProvider_WhenAgreed_...`, because this worker offers no capability).
