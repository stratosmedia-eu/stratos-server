// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Store;

/// <summary>Where the official catalog is (ORB-03). Its keys are not a setting: they are pinned (<see cref="OfficialCatalogKeys"/>).</summary>
/// <param name="OfficialCatalogUrl">The https URL of the official <c>catalog.json</c>.</param>
public sealed record StoreSettings(Uri OfficialCatalogUrl);
