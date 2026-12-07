// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.IO.Pipelines;

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>The two halves of a pipe over one stream.</summary>
/// <param name="Input">What the HTTP stack reads.</param>
/// <param name="Output">What the HTTP stack writes.</param>
internal sealed record StreamDuplexPipe(PipeReader Input, PipeWriter Output) : IDuplexPipe;
