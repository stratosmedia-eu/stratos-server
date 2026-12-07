// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Libraries;

/// <summary>
/// The body of <c>PUT /api/v1/libraries/{id}</c>: renames a library and replaces its roots. Server admins only.
/// The media type cannot change.
/// </summary>
/// <param name="Name">The new display name. Unique on the server.</param>
/// <param name="Roots">
/// The complete list of roots after the change. A root with the same kind and location as an existing one stays (with
/// its items); an existing root that is missing here is removed, and its items with it.
/// </param>
/// <param name="ConfirmItemRemoval">
/// Must be <c>true</c> to remove a root that still holds items. Without it the server answers 409 with the number of
/// items in <c>itemsToRemove</c> and changes nothing.
/// </param>
/// <param name="Content">
/// The new content of a video library (<c>films</c>, <c>series</c>, <c>homeVideos</c>). Omitted keeps the current one. Items
/// already in the library keep what they were resolved as: only files found from now on are resolved with the new content.
/// </param>
public sealed record UpdateLibraryRequest(string Name, IReadOnlyList<LibraryRootDto> Roots, bool ConfirmItemRemoval = false, LibraryContent? Content = null);
