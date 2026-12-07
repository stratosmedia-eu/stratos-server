// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Store;

/// <summary>One permission a package asks for, shown to the admin before it is installed.</summary>
/// <param name="Name">The permission's key, in the format of a plugin identifier.</param>
/// <param name="Description">What it allows, in plain words.</param>
public sealed record PackagePermissionDto(string Name, string Description);
