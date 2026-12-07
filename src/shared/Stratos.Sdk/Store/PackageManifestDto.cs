// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Store;

/// <summary>
/// The manifest of an Orbit package: the file <c>stratos-package.json</c> at the root of the package's ZIP archive
/// (ORB-01, docs/plugins/orbit-format.md).
/// </summary>
/// <param name="FormatVersion">The version of this format; 1.</param>
/// <param name="Id">The package's identifier, in the format of a plugin identifier; unique per kind within a store.</param>
/// <param name="Kind">Plugin or app.</param>
/// <param name="Name">The name shown to people.</param>
/// <param name="Version">The package's version, Semantic Versioning 2.0.0.</param>
/// <param name="MinServerVersion">The oldest server version it works with.</param>
/// <param name="MaintainerContact">An e-mail address or an https URL for breaking-change notices (D-18).</param>
/// <param name="Licenses">The licences of what the package contains, as SPDX identifiers.</param>
/// <param name="Permissions">What the package asks to be allowed.</param>
/// <param name="Files">Every file of the package but the manifest, with its size and SHA-256.</param>
public sealed record PackageManifestDto(
    int FormatVersion,
    string Id,
    PackageKind Kind,
    string Name,
    string Version,
    string MinServerVersion,
    string MaintainerContact,
    IReadOnlyList<string> Licenses,
    IReadOnlyList<PackagePermissionDto> Permissions,
    IReadOnlyList<PackageFileDto> Files);
