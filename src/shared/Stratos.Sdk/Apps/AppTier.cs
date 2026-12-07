// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Apps;

/// <summary>How big an app is (ROADMAP <c>APPS</c>): what a client has to give it on screen and how it is built.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<AppTier>))]
public enum AppTier
{
    /// <summary>A small panel or widget described by a UI schema; it brings no code of its own to the client.</summary>
    Micro,

    /// <summary>A small app or game with its own screen, for example a quiz or a board game.</summary>
    Mini,

    /// <summary>A whole app with several screens, its own section in the navigation.</summary>
    Full,
}
