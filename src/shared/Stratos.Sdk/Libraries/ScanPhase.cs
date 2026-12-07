// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Libraries;

/// <summary>
/// The stage a library scan is in. A scan passes through the working stages in the order listed and
/// ends in <see cref="Completed"/> or <see cref="Failed"/>.
/// </summary>
[JsonConverter(typeof(CamelCaseEnumConverter<ScanPhase>))]
public enum ScanPhase
{
    /// <summary>The scan is waiting to start.</summary>
    Queued,

    /// <summary>Walking the library roots and comparing the files with the database.</summary>
    Discovering,

    /// <summary>Working out what each new or changed file is.</summary>
    Resolving,

    /// <summary>Reading the technical details of the files (streams, duration).</summary>
    Probing,

    /// <summary>Fetching metadata from the providers.</summary>
    FetchingMetadata,

    /// <summary>Fetching and processing images.</summary>
    FetchingImages,

    /// <summary>The scan finished.</summary>
    Completed,

    /// <summary>The scan stopped because of an error, or a library root was offline.</summary>
    Failed,
}
