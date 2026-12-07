// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Apps;

/// <summary>A Stratos client an app is made for. A client shows only the apps that name it.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<AppClient>))]
public enum AppClient
{
    /// <summary>Stratos Media Player on desktops, phones, tablets and Android TV.</summary>
    Smp,

    /// <summary>Stratos Server Manager, on the desktop and in the browser.</summary>
    Ssm,

    /// <summary>The TV web client for Samsung Tizen and LG webOS.</summary>
    SmpTvWeb,
}
