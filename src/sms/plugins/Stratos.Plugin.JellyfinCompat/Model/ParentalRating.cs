// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Entities/ParentalRating.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>A parental rating with its score.</summary>
/// <param name="Name">The rating's name.</param>
/// <param name="Value">The score.</param>
/// <param name="RatingScore">The score with its sub-score.</param>
internal sealed record ParentalRating(string Name, int? Value, ParentalRatingScore? RatingScore);
