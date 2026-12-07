// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>One folder in a <see cref="DirectoryListingDto"/>.</summary>
/// <param name="Name">The name of the folder (or of the drive, <c>C:\</c>).</param>
/// <param name="Path">Its full path, ready to list next or to use as the location of a local root.</param>
public sealed record DirectoryEntryDto(string Name, string Path);
