// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Plugin.Photos.Stages;

/// <summary>Why a photo could not be read now. Scan-side only, never shown to a client.</summary>
public static class PhotoErrors
{
    /// <summary>The file could not be read now (the share is away); the stage is retried later.</summary>
    public static Error FileUnreadable { get; } = Error.Unexpected("photos.fileUnreadable", "The photo cannot be read now.");

    /// <summary>The photo's root is no longer in its library.</summary>
    public static Error RootMissing { get; } = Error.Unexpected("photos.rootMissing", "The photo's library root is gone.");
}
