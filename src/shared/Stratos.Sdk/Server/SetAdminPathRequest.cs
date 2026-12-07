// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>Request to choose the path of the web admin.</summary>
/// <param name="Path">The new path: letters, digits and dashes, at least 6 characters, not a common name.</param>
public sealed record SetAdminPathRequest(string Path);
