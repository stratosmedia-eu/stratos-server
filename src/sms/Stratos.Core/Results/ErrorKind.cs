// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Results;

/// <summary>
/// The category of an expected failure. The API host maps it to an HTTP status code and a problem type.
/// </summary>
public enum ErrorKind
{
    /// <summary>The input is malformed or breaks a domain rule (HTTP 400).</summary>
    Validation,

    /// <summary>The thing asked for does not exist, or the caller may not know that it exists (HTTP 404).</summary>
    NotFound,

    /// <summary>The operation collides with the current state, such as a name that is already taken (HTTP 409).</summary>
    Conflict,

    /// <summary>The caller is known but may not do this (HTTP 403).</summary>
    Forbidden,

    /// <summary>The caller is not signed in, or their credentials or token are not valid (HTTP 401).</summary>
    Unauthorized,

    /// <summary>The caller tried too often in a short time and has to wait (HTTP 429).</summary>
    RateLimited,

    /// <summary>Something failed that the caller cannot fix (HTTP 500).</summary>
    Unexpected,

    /// <summary>The request is well-formed, but the server cannot act on it in its current setup (HTTP 422).</summary>
    Unprocessable,
}
