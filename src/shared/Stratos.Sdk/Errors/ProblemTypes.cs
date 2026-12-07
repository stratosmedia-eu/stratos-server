// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Errors;

/// <summary>
/// The catalog of problem type URIs the Stratos API returns in <see cref="ProblemDetailsDto.Type"/>.
/// </summary>
/// <remarks>
/// A client decides what to do from the type URI, never from the title or detail text, which are for
/// people and may be translated. A type is never renamed or reused; new ones are added here first.
/// </remarks>
public static class ProblemTypes
{
    /// <summary>The prefix shared by every Stratos problem type.</summary>
    public const string BaseUri = "https://stratosmedia.eu/errors/";

    /// <summary>The RFC 9457 default type: the problem has no meaning beyond its HTTP status code.</summary>
    public const string AboutBlank = "about:blank";

    /// <summary>HTTP 400. The request body, query, or route values failed validation.</summary>
    public const string Validation = BaseUri + "validation";

    /// <summary>HTTP 401. No access token, or one that is invalid, expired, or revoked.</summary>
    public const string Unauthorized = BaseUri + "unauthorized";

    /// <summary>HTTP 403. The caller is signed in but may not do this.</summary>
    public const string Forbidden = BaseUri + "forbidden";

    /// <summary>
    /// HTTP 404. The resource does not exist, or the caller's profile may not see it. The two cases
    /// are deliberately indistinguishable.
    /// </summary>
    public const string NotFound = BaseUri + "not-found";

    /// <summary>HTTP 409. The request conflicts with the current state, for example a duplicate name.</summary>
    public const string Conflict = BaseUri + "conflict";

    /// <summary>HTTP 422. The request is well-formed, but the server cannot act on it, for example a library of a media type without an enabled plugin.</summary>
    public const string Unprocessable = BaseUri + "unprocessable";

    /// <summary>HTTP 429. Too many requests; retry after the time in the <c>Retry-After</c> header.</summary>
    public const string RateLimited = BaseUri + "rate-limited";

    /// <summary>HTTP 500. An unexpected server error. The details are in the server log under the trace ID.</summary>
    public const string Internal = BaseUri + "internal";

    /// <summary>HTTP 503. The server, or something it depends on, is temporarily unavailable.</summary>
    public const string Unavailable = BaseUri + "unavailable";
}
