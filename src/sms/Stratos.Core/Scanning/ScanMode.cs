// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Scanning;

/// <summary>How thoroughly a library scan treats files it already knows (LIB-03.3).</summary>
public enum ScanMode
{
    /// <summary>Only new files and files whose size or modification time changed go through the pipeline. The default.</summary>
    Incremental,

    /// <summary>Every file goes through the pipeline again, also unchanged ones, and every failed stage is retried.</summary>
    Full,
}
