// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Subtitles;

/// <summary>Where a downloaded subtitle ended up (BAB-02.2).</summary>
/// <param name="Subtitle">The track as it is now listed for the item.</param>
/// <param name="KeptInDataFolderBecause">
/// <c>null</c> when the file lies in the library, beside its video. Otherwise why it could not be written there, as a sentence
/// for the server admin; the file is then in the server's data folder.
/// </param>
public sealed record StoredSubtitle(ExternalSubtitle Subtitle, string? KeptInDataFolderBecause);
