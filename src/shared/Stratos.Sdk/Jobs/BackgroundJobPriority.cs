// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Jobs;

/// <summary>How urgent a background job is (TRK-01). Higher priorities run first.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<BackgroundJobPriority>))]
public enum BackgroundJobPriority
{
    /// <summary>Whenever the server is idle: analysis of a whole library after a scan.</summary>
    Low,

    /// <summary>The default.</summary>
    Normal,

    /// <summary>Someone waits for it, such as an admin who asked for it now. Runs even while analysis is paused.</summary>
    High,
}
