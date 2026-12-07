// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Server;

/// <summary>
/// How the server writes a time of day in the texts it produces itself (DECISIONS.md D-16).
/// </summary>
[JsonConverter(typeof(CamelCaseEnumConverter<TimeFormat>))]
public enum TimeFormat
{
    /// <summary>The 24-hour clock (<c>18:30</c>).</summary>
    TwentyFourHour,

    /// <summary>The 12-hour clock (<c>6:30 PM</c>).</summary>
    TwelveHour,
}
