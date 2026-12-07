// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Server;

/// <summary>
/// The order of day, month, and year in the dates the server writes itself (DECISIONS.md D-16).
/// </summary>
[JsonConverter(typeof(CamelCaseEnumConverter<DateFormat>))]
public enum DateFormat
{
    /// <summary>Day, month, year (<c>31.12.2026</c>).</summary>
    DayMonthYear,

    /// <summary>Month, day, year (<c>12/31/2026</c>).</summary>
    MonthDayYear,

    /// <summary>Year, month, day (<c>2026-12-31</c>).</summary>
    YearMonthDay,
}
