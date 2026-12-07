// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// Which libraries an account may see, set by the server admin (DECISIONS.md D-13, D-16). Body of
/// <c>PUT /api/v1/accounts/{id}/libraries</c>.
/// </summary>
/// <param name="AllLibraries">Every library, also those added later.</param>
/// <param name="LibraryIds">The libraries when <paramref name="AllLibraries"/> is <c>false</c>; ignored otherwise.</param>
public sealed record SetLibraryAccessRequest(bool AllLibraries, IReadOnlyList<Guid>? LibraryIds = null);
