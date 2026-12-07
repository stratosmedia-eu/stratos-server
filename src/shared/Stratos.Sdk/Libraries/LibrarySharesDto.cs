// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Libraries;

/// <summary>
/// Who a home-video library is shared with: the answer of <c>GET /api/v1/libraries/{id}/shares</c> and the body of
/// <c>PUT</c> on the same route (HOMEVID). The owner's profiles always see the library and are not listed.
/// </summary>
/// <param name="AccountIds">The accounts besides the owner whose profiles may see the library. Empty: private.</param>
public sealed record LibrarySharesDto(IReadOnlyList<Guid> AccountIds);
