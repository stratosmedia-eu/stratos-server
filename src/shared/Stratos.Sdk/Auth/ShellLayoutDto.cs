// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// A profile's shell layout (S7020), stored with the profile's other preferences so it follows the profile to every device.
/// </summary>
/// <param name="Bar">Which edge the bar sits on: <c>top</c> (default) or <c>bottom</c>. Phones keep their bottom navigation either way.</param>
/// <param name="Rail">Which side the rail sits on: <c>left</c> (default) or <c>right</c>.</param>
public sealed record ShellLayoutDto(string Bar, string Rail);
