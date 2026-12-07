// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Podcasts.Feeds;

/// <summary>What a conditional feed request brought back.</summary>
/// <param name="NotModified"><c>true</c> when the server answered 304: the stored feed is current.</param>
/// <param name="Document">The feed's bytes; empty when not modified.</param>
/// <param name="ETag">The validator to send next time as <c>If-None-Match</c>, or <c>null</c>.</param>
/// <param name="LastModified">The value to send next time as <c>If-Modified-Since</c>, or <c>null</c>.</param>
public sealed record FeedFetch(bool NotModified, ReadOnlyMemory<byte> Document, string? ETag, string? LastModified)
{
    /// <summary>Gets the answer to a request whose feed did not change.</summary>
    /// <param name="etag">The validator the server sent with the 304, else the one sent.</param>
    /// <param name="lastModified">The date the server sent with the 304, else the one sent.</param>
    /// <returns>The answer.</returns>
    public static FeedFetch Unchanged(string? etag, string? lastModified) => new(true, ReadOnlyMemory<byte>.Empty, etag, lastModified);
}
