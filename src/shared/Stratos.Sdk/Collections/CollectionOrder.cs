// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Collections;

/// <summary>The order a collection lists and plays its titles in (COLL-01).</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<CollectionOrder>))]
public enum CollectionOrder
{
    /// <summary>By release: the year, then the title. The default.</summary>
    Release,

    /// <summary>The order someone set by hand.</summary>
    Manual,
}
