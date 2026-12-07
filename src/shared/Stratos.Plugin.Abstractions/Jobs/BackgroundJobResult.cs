// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Abstractions.Jobs;

/// <summary>How one run of a job ended (TRK-01).</summary>
public sealed record BackgroundJobResult
{
    private BackgroundJobResult(bool succeeded, bool retry, string? error)
    {
        Succeeded = succeeded;
        Retry = retry;
        Error = error;
    }

    /// <summary>Gets the result of a job that did its work.</summary>
    public static BackgroundJobResult Success { get; } = new(true, false, null);

    /// <summary>Gets a value indicating whether the job did its work.</summary>
    public bool Succeeded { get; }

    /// <summary>Gets a value indicating whether a failed job is worth another attempt.</summary>
    public bool Retry { get; }

    /// <summary>Gets what went wrong, for the admin; <c>null</c> on success.</summary>
    public string? Error { get; }

    /// <summary>A failure that may pass: the server tries again later, up to the kind's attempts.</summary>
    /// <param name="error">What went wrong, for the admin. Never secrets.</param>
    /// <returns>The result.</returns>
    public static BackgroundJobResult RetryLater(string error) => new(false, true, Require(error));

    /// <summary>A failure that another attempt would not fix (the file is not a video, say): the job ends as failed.</summary>
    /// <param name="error">What went wrong, for the admin. Never secrets.</param>
    /// <returns>The result.</returns>
    public static BackgroundJobResult Fail(string error) => new(false, false, Require(error));

    private static string Require(string error) =>
        string.IsNullOrWhiteSpace(error) ? throw new ArgumentException("Say what went wrong.", nameof(error)) : error;
}
