// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Podcasts.Refresh;

/// <summary>What one feed refresh changed.</summary>
/// <param name="NotModified"><c>true</c> when the server said the feed had not changed (304).</param>
/// <param name="Added">The new episodes.</param>
/// <param name="Updated">The episodes the feed still lists, stored again.</param>
public readonly record struct RefreshSummary(bool NotModified, int Added, int Updated);
