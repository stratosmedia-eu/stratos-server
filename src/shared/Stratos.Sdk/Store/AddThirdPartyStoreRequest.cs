// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Store;

/// <summary>Adds a third-party store by URL (<c>POST /api/v1/store/third-party/stores</c>, ORB-03).</summary>
/// <param name="Url">The https URL of the store's <c>catalog.json</c>.</param>
/// <param name="AcceptUnverified">
/// <c>true</c> once the admin has read and accepted the warning: "unofficial, not reviewed by Stratos" (D-05). Without
/// it the store is not added.
/// </param>
/// <param name="Name">The name to show; the URL's host when absent.</param>
public sealed record AddThirdPartyStoreRequest(string Url, bool AcceptUnverified, string? Name = null);
