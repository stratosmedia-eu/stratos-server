// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Plugins;

/// <summary>How far an extension that has failed is from being used normally again.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<ExtensionHealthState>))]
public enum ExtensionHealthState
{
    /// <summary>The extension failed recently but is still called.</summary>
    Failing,

    /// <summary>The extension is in quarantine: it failed too often in a row and is not called.</summary>
    Quarantined,

    /// <summary>The quarantine has run out and one trial call decides whether the extension is used again.</summary>
    Retrying,
}
