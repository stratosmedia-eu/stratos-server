// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Libraries;

/// <summary>A letter in the A–Z index of a library and the number of visible items in it.</summary>
/// <param name="Letter">The initial of the folded sort title, A–Z or # for other characters.</param>
/// <param name="ItemCount">The number of visible items in the bucket.</param>
public sealed record LibraryLetterDto(string Letter, int ItemCount);
