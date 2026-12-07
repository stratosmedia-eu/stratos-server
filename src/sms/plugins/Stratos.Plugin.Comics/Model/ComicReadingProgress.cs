// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Comics.Model;

/// <summary>A profile's last page and the page count for one issue.</summary>
public sealed record ComicReadingProgress(Guid ProfileId, Guid IssueId, int Page, int PageCount, DateTimeOffset UpdatedAt)
{
    /// <summary>Gets whether the profile has read the final page.</summary>
    public bool IsCompleted => Page == PageCount;
}
