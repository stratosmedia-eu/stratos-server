// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.MediaServer.Intro;

/// <summary>The errors of audio fingerprinting.</summary>
public static class IntroErrors
{
    /// <summary>Gets the error for a server without <c>fpcalc</c>.</summary>
    public static Error FpcalcMissing { get; } = Error.Unexpected(
        "intro.fpcalcMissing",
        "fpcalc (Chromaprint) was not found. Install it or set Stratos:Intro:FpcalcPath; intro detection is off until then.");

    /// <summary>Gets the error for an <c>fpcalc</c> run that failed or printed something unreadable.</summary>
    public static Error FpcalcFailed { get; } = Error.Unexpected(
        "intro.fpcalcFailed",
        "fpcalc could not fingerprint this audio.");

    /// <summary>Gets the error for a failed <c>fpcalc</c> run, with what it printed (D25: the cause is visible in the job).</summary>
    /// <param name="detail">A short text without paths, for example <c>exit 3: Error decoding audio</c>.</param>
    /// <returns>An error with the code of <see cref="FpcalcFailed"/> and the detail in its message.</returns>
    public static Error FpcalcFailedWith(string detail) =>
        Error.Unexpected(FpcalcFailed.Code, $"fpcalc could not fingerprint this audio ({detail}).");

    /// <summary>Gets the text a job records for a failed fingerprint: the code, and the detail when the error has one.</summary>
    /// <param name="error">The error <see cref="IFpcalc"/> returned.</param>
    /// <returns>The code alone for the plain error, else <c>code (detail)</c> taken from the message.</returns>
    public static string JobText(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.Code == FpcalcFailed.Code && error.Message != FpcalcFailed.Message
            ? $"{error.Code} {error.Message[(error.Message.IndexOf('(', StringComparison.Ordinal))..].TrimEnd('.')}"
            : error.Code;
    }
}
