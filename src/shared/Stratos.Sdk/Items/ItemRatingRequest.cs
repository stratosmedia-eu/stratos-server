// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Items;

/// <summary>The rating a profile gives an item (VID-08.5a): 0.5 to 5.0 stars in half steps; anything else is a 400.</summary>
/// <param name="Stars">The stars, for example <c>3.5</c>.</param>
public sealed record ItemRatingRequest(double Stars);
