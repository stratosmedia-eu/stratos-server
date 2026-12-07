// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Abstractions.Metadata;

/// <summary>How a metadata lookup ended.</summary>
public enum MetadataStatus
{
    /// <summary>The source knows the item; the result carries what it knows.</summary>
    Found,

    /// <summary>The source was asked and does not know the item. Asking again soon will not help.</summary>
    NotFound,

    /// <summary>
    /// The source could not be asked: no API key is configured, it is rate limited, or it is down. The
    /// server tries again later.
    /// </summary>
    Unavailable,
}
