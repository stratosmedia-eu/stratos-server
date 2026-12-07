// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Protocol;

/// <summary>How the host and a worker are connected. Never over TCP: only the local machine can reach a worker.</summary>
public enum WorkerEndpointKind
{
    /// <summary>A Unix domain socket (Linux, macOS, and Windows 10 1803 or later).</summary>
    UnixSocket,

    /// <summary>A named pipe (Windows).</summary>
    NamedPipe,
}
