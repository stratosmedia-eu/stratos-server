// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Jobs;

/// <summary>Why background analysis jobs are currently paused (TRK-05).</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<AnalysisPauseReason>))]
public enum AnalysisPauseReason
{
    /// <summary>Analysis is not paused.</summary>
    None,

    /// <summary>Paused while a live transcoding session is running.</summary>
    Transcoding,

    /// <summary>Paused because the server's local time is outside all scheduled analysis windows.</summary>
    OutsideWindow,

    /// <summary>Manually paused by a server administrator until a chosen time.</summary>
    PausedUntil,
}
