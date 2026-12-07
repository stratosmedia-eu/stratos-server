// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

//! A minimal Stratos plugin worker in Rust (OOP-05): the launch rules of docs/plugins/protocol.md section 1, the
//! handshake, ping and shutdown. It implements no capability, which is a valid worker: the conformance suite skips
//! the metadata checks for a worker that does not offer them. It proves the protocol is not tied to .NET.

use std::sync::Mutex;
use std::time::Duration;

use tokio::io::{AsyncBufReadExt, BufReader};
use tokio::net::UnixListener;
use tokio::sync::Notify;
use tokio_stream::wrappers::UnixListenerStream;
use tonic::{Request, Response, Status};

mod v1 {
    tonic::include_proto!("stratos.plugin.v1");
}
use std::sync::Arc;
use v1::plugin_worker_server::{PluginWorker, PluginWorkerServer};
use v1::{HandshakeRequest, HandshakeResponse, PingRequest, PingResponse, ShutdownRequest, ShutdownResponse};

const PROTOCOL_VERSION: u32 = 1;
const PLUGIN_ID: &str = "sample_worker_rust";
const PLUGIN_VERSION: &str = "1.0.0";
const TOKEN_LENGTH: usize = 43;
const BEARER: &str = "Bearer ";

/// Per-launch state: the token and whether the handshake has been made.
struct Worker {
    token: String,
    handshaken: Mutex<bool>,
    stop: Arc<Notify>,
}

impl Worker {
    /// A call without the launch token fails UNAUTHENTICATED; the comparison does not stop at the first difference.
    fn authenticate<T>(&self, request: &Request<T>) -> Result<(), Status> {
        let presented = request
            .metadata()
            .get("authorization")
            .and_then(|value| value.to_str().ok())
            .and_then(|value| value.strip_prefix(BEARER))
            .unwrap_or("");
        let expected = self.token.as_bytes();
        let presented = presented.as_bytes();
        let mut difference = (presented.len() != expected.len()) as u8;
        for (index, byte) in expected.iter().enumerate() {
            difference |= presented.get(index).map_or(1, |each| each ^ byte);
        }
        if difference == 0 { Ok(()) } else { Err(Status::unauthenticated("Missing or wrong launch token.")) }
    }

    /// Every call but the handshake needs a completed handshake.
    fn require_handshake(&self) -> Result<(), Status> {
        if *self.handshaken.lock().expect("lock") { Ok(()) } else { Err(Status::failed_precondition("Handshake first.")) }
    }
}

#[tonic::async_trait]
impl PluginWorker for Arc<Worker> {
    async fn handshake(&self, request: Request<HandshakeRequest>) -> Result<Response<HandshakeResponse>, Status> {
        self.authenticate(&request)?;
        let offer = request.into_inner();
        if !offer.protocol_versions.contains(&PROTOCOL_VERSION) {
            return Err(Status::failed_precondition("No common protocol version."));
        }
        let mut handshaken = self.handshaken.lock().expect("lock");
        if *handshaken {
            return Err(Status::failed_precondition("The handshake was already made."));
        }
        *handshaken = true;
        // This worker implements no capability, so none of the offered ones is agreed.
        Ok(Response::new(HandshakeResponse {
            protocol_version: PROTOCOL_VERSION,
            plugin_id: PLUGIN_ID.to_string(),
            plugin_version: PLUGIN_VERSION.to_string(),
            capabilities: Vec::new(),
        }))
    }

    async fn ping(&self, request: Request<PingRequest>) -> Result<Response<PingResponse>, Status> {
        self.authenticate(&request)?;
        self.require_handshake()?;
        Ok(Response::new(PingResponse { sequence: request.into_inner().sequence }))
    }

    async fn shutdown(&self, request: Request<ShutdownRequest>) -> Result<Response<ShutdownResponse>, Status> {
        self.authenticate(&request)?;
        self.require_handshake()?;
        // Answer first, then stop: the host waits for the answer before it waits for the exit.
        let stop = Arc::clone(&self.stop);
        tokio::spawn(async move {
            tokio::time::sleep(Duration::from_millis(50)).await;
            stop.notify_one();
        });
        Ok(Response::new(ShutdownResponse {}))
    }
}

fn fail(message: &str) -> ! {
    eprintln!("{message}");
    std::process::exit(2);
}

#[tokio::main]
async fn main() {
    let endpoint = std::env::var("STRATOS_PLUGIN_ENDPOINT").unwrap_or_default();
    let Some(path) = endpoint.strip_prefix("unix:").filter(|path| path.starts_with('/') && !path.contains("..")) else {
        fail("STRATOS_PLUGIN_ENDPOINT is not a valid unix: endpoint.");
    };
    let mut line = String::new();
    BufReader::new(tokio::io::stdin()).read_line(&mut line).await.unwrap_or_default();
    let token = line.trim_end_matches(['\r', '\n']).to_string();
    if token.len() != TOKEN_LENGTH || !token.chars().all(|c| c.is_ascii_alphanumeric() || c == '-' || c == '_') {
        fail("The first line of standard input is not a launch token.");
    }

    let listener = UnixListener::bind(path).unwrap_or_else(|error| fail(&format!("Cannot listen on the endpoint: {error}")));
    let stop = Arc::new(Notify::new());
    let worker = Arc::new(Worker { token, handshaken: Mutex::new(false), stop: Arc::clone(&stop) });
    let result = tonic::transport::Server::builder()
        .add_service(PluginWorkerServer::new(worker))
        .serve_with_incoming_shutdown(UnixListenerStream::new(listener), async move { stop.notified().await })
        .await;
    if let Err(error) = result {
        fail(&format!("The server stopped with an error: {error}"));
    }
}
