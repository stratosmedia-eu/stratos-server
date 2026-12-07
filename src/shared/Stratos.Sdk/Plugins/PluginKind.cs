// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Plugins;

/// <summary>
/// What a plugin is to the server: the owner of a media type, or an addition to one.
/// </summary>
[JsonConverter(typeof(CamelCaseEnumConverter<PluginKind>))]
public enum PluginKind
{
    /// <summary>
    /// The plugin owns one <see cref="MediaType"/>: it decides which files belong to it, what item each
    /// file is, and where its metadata comes from. At most one domain provider is active per media type.
    /// </summary>
    DomainProvider,

    /// <summary>
    /// The plugin adds to the server or to a domain provider through extension points (a metadata source,
    /// an enricher, an API surface). Any number can be active.
    /// </summary>
    Extension,
}
