// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>One built-in profile avatar a profile can choose.</summary>
/// <param name="Key">The avatar's key (a name, not a UUID), for example <c>ringed-ocean</c>; send it back as <c>AvatarId</c> to choose it.</param>
/// <param name="Name">The name shown to people and read by screen readers, for example "Ringed ocean".</param>
/// <param name="Url">The picture's address, relative to the server's base URL (256 pixels square).</param>
public sealed record AvatarDto(string Key, string Name, string Url);
