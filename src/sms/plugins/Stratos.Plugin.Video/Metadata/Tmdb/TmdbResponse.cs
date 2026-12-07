// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Video.Metadata.Tmdb;

/// <summary>How a request to TMDb ended.</summary>
internal enum TmdbOutcome
{
    /// <summary>TMDb answered and the answer was read.</summary>
    Ok,

    /// <summary>TMDb answered 404: it does not know what was asked for.</summary>
    NotFound,

    /// <summary>TMDb could not be asked, or its answer was no use (no key, 401, 429, 5xx, timeout, unreadable JSON).</summary>
    Unavailable,
}

/// <summary>The answer of TMDb to one request: a value, "not found", or "could not ask" with a short reason for the log.</summary>
/// <typeparam name="T">The type the JSON is read as.</typeparam>
internal readonly record struct TmdbResponse<T>(TmdbOutcome Outcome, T? Value, string? Reason)
    where T : class
{
    public static TmdbResponse<T> Ok(T value) => new(TmdbOutcome.Ok, value, null);

    public static TmdbResponse<T> NotFound() => new(TmdbOutcome.NotFound, null, null);

    public static TmdbResponse<T> Unavailable(string reason) => new(TmdbOutcome.Unavailable, null, reason);
}
