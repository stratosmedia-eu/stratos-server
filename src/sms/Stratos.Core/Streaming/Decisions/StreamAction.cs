// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Streaming.Decisions;

/// <summary>What happens to one stream when the server remuxes or transcodes (STR-02).</summary>
public enum StreamAction
{
    /// <summary>The file has no such stream, or it is not sent.</summary>
    None,

    /// <summary>The stream is copied unchanged into the new container.</summary>
    Copy,

    /// <summary>The stream is re-encoded.</summary>
    Transcode,
}
