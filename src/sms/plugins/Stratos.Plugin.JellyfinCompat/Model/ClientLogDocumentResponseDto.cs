// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>The answer to an uploaded client log. Written from the route's observed shape (<c>{"FileName": …}</c>), not copied.</summary>
/// <param name="FileName">The name the log was stored under. Stratos stores none, so it is empty.</param>
internal sealed record ClientLogDocumentResponseDto(string FileName);
