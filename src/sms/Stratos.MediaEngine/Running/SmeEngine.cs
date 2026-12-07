// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Running;

/// <summary>A working <c>sme</c> found at start (ENG-SME-01).</summary>
/// <param name="Path">The <c>sme</c> executable.</param>
/// <param name="Version">What <c>sme --version</c> printed (first line).</param>
internal sealed record SmeEngine(string Path, string Version);
