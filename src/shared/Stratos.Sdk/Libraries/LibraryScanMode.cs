// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Libraries;

/// <summary>How thoroughly a library scan treats files the server already knows.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<LibraryScanMode>))]
public enum LibraryScanMode
{
    /// <summary>Only new files and files whose size or modification time changed are processed. The default.</summary>
    Incremental,

    /// <summary>Every file is processed again, and every failed stage is retried.</summary>
    Full,
}
