// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>
/// Marks an endpoint as one of this plugin's routes and says how far it is. The route coverage table
/// (<c>COMPAT-ROUTES.md</c>) and the test that a disabled plugin leaves no route behind both read it.
/// </summary>
/// <param name="Status">How far the route is.</param>
internal sealed record CompatRouteMetadata(CompatRouteStatus Status);
