// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Items;

/// <summary>A genre of films and shows with the number of items the asking profile may see in it (CAPI-16).</summary>
/// <param name="Name">The genre name.</param>
/// <param name="ItemCount">How many visible items carry it.</param>
public sealed record ItemGenreDto(string Name, int ItemCount);
