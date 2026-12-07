// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Plugin.Video.Metadata.Omdb;

/// <summary>The errors of the OMDb client. Their messages never carry the key or the address of a request (security.md).</summary>
public static class OmdbErrors
{
    /// <summary>OMDb could not be reached or answered badly.</summary>
    public static Error Unavailable { get; } = Error.Unexpected("omdb.unavailable", "OMDb could not be reached.");

    /// <summary>OMDb refused the API key.</summary>
    public static Error KeyRejected { get; } = Error.Unexpected("omdb.keyRejected", "OMDb rejected the API key.");
}
