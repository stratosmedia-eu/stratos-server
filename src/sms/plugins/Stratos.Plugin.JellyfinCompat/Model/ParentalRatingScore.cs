// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Entities/ParentalRatingScore.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>The score of a parental rating.</summary>
/// <param name="Score">The score.</param>
/// <param name="SubScore">The sub-score, if any.</param>
internal sealed record ParentalRatingScore([property: System.Text.Json.Serialization.JsonPropertyName("score")] int Score, [property: System.Text.Json.Serialization.JsonPropertyName("subScore")] int? SubScore);
