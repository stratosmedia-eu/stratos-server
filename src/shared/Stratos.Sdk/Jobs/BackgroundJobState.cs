// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Jobs;

/// <summary>Where a background job stands (TRK-01).</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<BackgroundJobState>))]
public enum BackgroundJobState
{
    /// <summary>Waiting for its turn, or for its next attempt.</summary>
    Queued,

    /// <summary>Running now.</summary>
    Running,

    /// <summary>Done.</summary>
    Succeeded,

    /// <summary>Gave up: every attempt failed, or the handler said another would not help.</summary>
    Failed,
}
