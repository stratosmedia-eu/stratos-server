// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Items;

/// <summary>A studio with the number of items the asking profile may see that carry its name.</summary>
/// <param name="Name">The studio name.</param>
/// <param name="ItemCount">The number of visible items.</param>
public sealed record ItemStudioDto(string Name, int ItemCount);
