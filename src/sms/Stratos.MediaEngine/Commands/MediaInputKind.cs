// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Commands;

/// <summary>The kinds of <see cref="MediaInput"/>.</summary>
public enum MediaInputKind
{
    /// <summary>An absolute path on this server, read through FFmpeg's <c>file</c> protocol.</summary>
    File,

    /// <summary>An <c>http</c> URL on a loopback address, served by this server for a storage provider (D-11, NSRC-04).</summary>
    LoopbackHttp,
}
