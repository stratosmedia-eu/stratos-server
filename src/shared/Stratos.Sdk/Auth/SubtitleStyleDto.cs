// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// A profile's subtitle look (SUB-05.3), stored with the profile's other preferences so it follows the profile to every device.
/// </summary>
/// <param name="Size">Text size: <c>small</c>, <c>medium</c> (default) or <c>large</c>.</param>
/// <param name="Style">Preset: <c>shadow</c> (default), <c>box</c>, <c>contrast</c> (high contrast, for accessibility) or <c>inverse</c>.</param>
public sealed record SubtitleStyleDto(string Size, string Style);
