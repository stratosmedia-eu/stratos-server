// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Home;

/// <summary>What a row of the home screen shows (PROG-02).</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<HomeRowKind>))]
public enum HomeRowKind
{
    /// <summary>Items the profile started and did not finish, the latest first.</summary>
    ContinueWatching,

    /// <summary>The next unplayed episode of each series the profile is watching.</summary>
    NextUp,

    /// <summary>The newest movies and episodes of one library.</summary>
    RecentlyAdded,
}
