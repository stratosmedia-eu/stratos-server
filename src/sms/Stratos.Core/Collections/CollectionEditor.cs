// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Collections;

/// <summary>Who asks to change collections: the profile chosen on the device, and whether it is a server admin.</summary>
/// <param name="ProfileId">The profile.</param>
/// <param name="IsServerAdmin">Whether the profile manages the server (it may make and change server collections).</param>
public readonly record struct CollectionEditor(Guid ProfileId, bool IsServerAdmin);
