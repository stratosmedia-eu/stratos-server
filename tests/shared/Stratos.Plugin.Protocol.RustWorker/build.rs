// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

// Generates the gRPC code from the shared contract; protoc comes from a crate, so no tool needs installing.
fn main() -> Result<(), Box<dyn std::error::Error>> {
    // SAFETY: build scripts are single-threaded at this point.
    unsafe { std::env::set_var("PROTOC", protoc_bin_vendored::protoc_bin_path()?) };
    let protos = "../../../src/shared/Stratos.Plugin.Protocol/protos";
    println!("cargo:rerun-if-changed={protos}");
    tonic_prost_build::configure()
        .build_client(false)
        .compile_protos(&[format!("{protos}/stratos/plugin/v1/worker.proto")], &[protos.to_string()])?;
    Ok(())
}
