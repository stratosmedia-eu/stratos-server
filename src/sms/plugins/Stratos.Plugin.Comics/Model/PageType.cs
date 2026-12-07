// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Comics.Model;

/// <summary>What a page is, as ComicInfo.xml names it. Stored in lower camel case (<c>frontCover</c>).</summary>
public enum PageType
{
    /// <summary>A page of the story (the default).</summary>
    Story,

    /// <summary>The front cover.</summary>
    FrontCover,

    /// <summary>An inner cover.</summary>
    InnerCover,

    /// <summary>A roundup page.</summary>
    Roundup,

    /// <summary>An advertisement.</summary>
    Advertisement,

    /// <summary>An editorial page.</summary>
    Editorial,

    /// <summary>A letters page.</summary>
    Letters,

    /// <summary>A preview of another comic.</summary>
    Preview,

    /// <summary>The back cover.</summary>
    BackCover,

    /// <summary>Something else.</summary>
    Other,

    /// <summary>A page to leave out when reading.</summary>
    Deleted,
}
