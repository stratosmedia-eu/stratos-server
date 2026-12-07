// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Comics.Model;

/// <summary>Which way pages turn. Stored in lower case (<c>ltr</c>, <c>rtl</c>).</summary>
public enum ReadingDirection
{
    /// <summary>Left to right: western comics.</summary>
    Ltr,

    /// <summary>Right to left: manga (ComicInfo <c>Manga=YesAndRightToLeft</c>).</summary>
    Rtl,
}
