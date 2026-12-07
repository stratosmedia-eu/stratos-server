// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Sdk.Paging;

/// <summary>
/// Which page of a collection the caller wants (<c>?page=1&amp;pageSize=20</c>).
/// </summary>
/// <param name="Page">The page number, starting at 1.</param>
/// <param name="PageSize">
/// The number of items per page, from 1 to <see cref="MaxPageSize"/>. Defaults to <see cref="DefaultPageSize"/>.
/// </param>
/// <remarks>
/// The record does not validate itself, so that an endpoint can report out-of-range values as a
/// validation error. Code that would rather correct them calls <see cref="Normalize"/>.
/// </remarks>
public sealed record PageRequest(int Page = PageRequest.FirstPage, int PageSize = PageRequest.DefaultPageSize)
{
    /// <summary>The number of the first page.</summary>
    public const int FirstPage = 1;

    /// <summary>The page size used when the caller does not send one.</summary>
    public const int DefaultPageSize = 20;

    /// <summary>The largest page size the API accepts.</summary>
    public const int MaxPageSize = 100;

    /// <summary>
    /// Whether <see cref="Page"/> and <see cref="PageSize"/> are inside the ranges the API accepts.
    /// </summary>
    [JsonIgnore]
    public bool IsValid => Page >= FirstPage && PageSize is >= 1 and <= MaxPageSize;

    /// <summary>
    /// The number of items before this page, for an SQL <c>OFFSET</c>. Only meaningful when
    /// <see cref="IsValid"/> is <c>true</c>.
    /// </summary>
    [JsonIgnore]
    public long Offset => (long)(Page - FirstPage) * PageSize;

    /// <summary>Returns a request with out-of-range values corrected.</summary>
    /// <returns>
    /// A request whose page is at least 1 and whose page size is between 1 and <see cref="MaxPageSize"/>.
    /// A page size below 1 becomes <see cref="DefaultPageSize"/>; one above the maximum becomes the maximum.
    /// </returns>
    public PageRequest Normalize() => new(
        Math.Max(Page, FirstPage),
        PageSize < 1 ? DefaultPageSize : Math.Min(PageSize, MaxPageSize));
}
