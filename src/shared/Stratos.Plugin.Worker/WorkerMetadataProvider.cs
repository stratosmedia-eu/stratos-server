// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Sdk;

namespace Stratos.Plugin.Worker;

/// <summary>A metadata implementation and the item kinds it advertises to the host.</summary>
/// <param name="Provider">The author's Abstractions implementation.</param>
/// <param name="Kinds">The explicitly supported kinds, including any custom kinds.</param>
public sealed record WorkerMetadataProvider(IMetadataProvider Provider, IReadOnlyList<ItemKind> Kinds);
