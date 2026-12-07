// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Store;

/// <summary>One file of a package, as its manifest lists it (ORB-01).</summary>
/// <param name="Path">The path inside the package, relative, with <c>/</c> between folders.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="Sha256">The SHA-256 of the file's bytes, 64 lowercase hexadecimal digits.</param>
/// <param name="Rid">
/// The .NET runtime identifier the file is for (<c>linux-x64</c>, <c>win-arm64</c>, <c>osx-arm64</c>); absent for a file
/// every platform uses.
/// </param>
public sealed record PackageFileDto(string Path, long Size, string Sha256, string? Rid = null);
