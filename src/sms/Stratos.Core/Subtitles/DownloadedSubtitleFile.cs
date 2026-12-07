// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Subtitles;

/// <summary>A downloaded subtitle kept in the server's data folder, because its library could not be written (BAB-02.2).</summary>
/// <param name="Name">The file name, unique among the files of its item.</param>
/// <param name="SizeBytes">The size of the file.</param>
/// <param name="ModifiedAt">When the file was written, in UTC.</param>
public sealed record DownloadedSubtitleFile(string Name, long SizeBytes, DateTimeOffset ModifiedAt);
