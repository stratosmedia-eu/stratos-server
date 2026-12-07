// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Collections;

/// <summary>Who a collection belongs to (COLL-01, GLOSSARY: collection).</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<CollectionOwner>))]
public enum CollectionOwner
{
    /// <summary>The server: every profile sees it when it may see at least one of its titles; server admins manage it.</summary>
    Server,

    /// <summary>One profile: private to it (DECISIONS.md D-14), and only that profile changes it.</summary>
    Profile,
}
