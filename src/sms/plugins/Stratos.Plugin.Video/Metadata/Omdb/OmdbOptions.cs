// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Video.Metadata.Omdb;

/// <summary>The OMDb settings (VID-08.3b). The key is not here: it is set by the admin and kept in the protected key store.</summary>
public sealed class OmdbOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Omdb";

    /// <summary>Gets the address of the OMDb API.</summary>
    public string BaseUrl { get; init; } = "https://www.omdbapi.com/";

    /// <summary>Gets the time limit of one request.</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(10);
}
