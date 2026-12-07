// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Libraries;

/// <summary>
/// What a video library holds. It tells the item resolver what to expect, so that a film named like an episode
/// (<c>Show.2003.1080p.mkv</c>) is not read as one, and the other way round (GLOSSARY: library content).
/// </summary>
[JsonConverter(typeof(CamelCaseEnumConverter<LibraryContent>))]
public enum LibraryContent
{
    /// <summary>Only films. No file is ever an episode; a file that is not a film is left unresolved.</summary>
    Films,

    /// <summary>Only series. No file is ever a film; a file that is not an episode is left unresolved.</summary>
    Series,

    /// <summary>
    /// The household's own recordings (HOMEVID): no file is a film or an episode, nothing is looked up at an outside
    /// service, and the library is <b>private</b> to the account that owns it, until that account shares it with chosen
    /// accounts. Set at creation; a library cannot become or stop being one later.
    /// </summary>
    HomeVideos,
}
