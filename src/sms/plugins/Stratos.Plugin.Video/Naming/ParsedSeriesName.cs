// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Video.Naming;

/// <summary>A series name read from a folder name.</summary>
/// <param name="Name">The series name, without year and release tags.</param>
/// <param name="Year">The first-air year from a <c>(2019)</c> in the folder name, or <c>null</c>.</param>
internal sealed record ParsedSeriesName(string Name, int? Year);
