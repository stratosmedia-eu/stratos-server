// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Plugin.Comics.Reading;

/// <summary>Why a comic file could not be read. Scan-side only, never shown to a client.</summary>
public static class ComicErrors
{
    /// <summary>The file is not a readable comic archive (broken, encrypted, hostile, or another format).</summary>
    public static Error Malformed { get; } = Error.Unprocessable("comics.malformed", "The file is not a readable comic archive.");

    /// <summary>The archive holds no page image.</summary>
    public static Error NoPages { get; } = Error.NotFound("comics.noPages", "The comic has no page images.");

    /// <summary>The file could not be read now (the share is away); the stage is retried later.</summary>
    public static Error FileUnreadable { get; } = Error.Unexpected("comics.fileUnreadable", "The comic file cannot be read now.");

    /// <summary>The comic's root is no longer in its library.</summary>
    public static Error RootMissing { get; } = Error.Unexpected("comics.rootMissing", "The comic's library root is gone.");
}
