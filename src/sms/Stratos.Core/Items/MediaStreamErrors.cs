// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Items;

/// <summary>The errors of media streams. Codes start with <c>mediaStream.</c>.</summary>
public static class MediaStreamErrors
{
    /// <summary>Gets the error for a negative stream index.</summary>
    public static Error IndexInvalid { get; } = Error.Validation(
        "mediaStream.indexInvalid",
        "A stream index cannot be negative.");

    /// <summary>Gets the error for a codec name that is empty, too long, or contains white space.</summary>
    public static Error CodecInvalid { get; } = Error.Validation(
        "mediaStream.codecInvalid",
        $"A codec name has 1 to {MediaStream.MaxCodecLength} characters and no white space.");

    /// <summary>Gets the error for a language that is not a language tag.</summary>
    public static Error LanguageInvalid { get; } = Error.Validation(
        "mediaStream.languageInvalid",
        $"A language is a tag of letters, digits, and '-', at most {MediaStream.MaxLanguageLength} characters (eng, pt-BR).");

    /// <summary>Creates the error for a text that is too long or contains control characters.</summary>
    /// <param name="field">The name of the member (<c>title</c>).</param>
    /// <returns>A <see cref="ErrorKind.Validation"/> error.</returns>
    public static Error TextInvalid(string field) => Error.Validation(
        "mediaStream.textInvalid",
        $"The stream's {field} is too long or contains control characters.");

    /// <summary>Creates the error for a number that must be greater than zero and is not.</summary>
    /// <param name="field">The name of the member (<c>bitrate</c>).</param>
    /// <returns>A <see cref="ErrorKind.Validation"/> error.</returns>
    public static Error ValueInvalid(string field) => Error.Validation(
        "mediaStream.valueInvalid",
        $"The stream's {field} must be greater than zero.");

    /// <summary>Creates the error for a member that streams of this kind do not have.</summary>
    /// <param name="field">The name of the member (<c>channels</c>).</param>
    /// <param name="kind">The kind of the stream.</param>
    /// <returns>A <see cref="ErrorKind.Validation"/> error.</returns>
    public static Error NotApplicable(string field, MediaStreamKind kind) => Error.Validation(
        "mediaStream.notApplicable",
        $"A stream of kind '{kind}' has no {field}.");
}
