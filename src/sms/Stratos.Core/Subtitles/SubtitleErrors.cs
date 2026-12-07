// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Subtitles;

/// <summary>The errors of subtitle delivery (SUB-02) and of storing downloads (BAB-02.2). Codes start with <c>subtitle.</c>.</summary>
public static class SubtitleErrors
{
    /// <summary>Gets the error for a subtitle track that the item does not have.</summary>
    /// <param name="index">The track index asked for.</param>
    /// <returns>A <see cref="ErrorKind.NotFound"/> error.</returns>
    public static Error NotFound(int index) => Error.NotFound(
        "subtitle.notFound",
        $"This item has no subtitle track {index}.");

    /// <summary>Gets the error for a picture subtitle (VobSub, PGS) that cannot be sent as text.</summary>
    public static Error NeedsBurnIn { get; } = Error.Unprocessable(
        "subtitle.needsBurnIn",
        "These subtitles are pictures and cannot be sent as text. Play with the subtitles burned into the video, or on a player that draws them.");

    /// <summary>Gets the error for storing a subtitle for something that is not a video file of a video library.</summary>
    public static Error NoVideo { get; } = Error.Unprocessable(
        "subtitle.noVideo",
        "Subtitles can only be added to a video file of a video library.");

    /// <summary>Gets the error for a downloaded subtitle whose language the server does not know.</summary>
    public static Error LanguageUnknown { get; } = Error.Validation(
        "subtitle.languageUnknown",
        "The language of these subtitles is not known.");

    /// <summary>Gets the error for a downloaded subtitle in a format the server does not keep.</summary>
    public static Error FormatNotSupported { get; } = Error.Validation(
        "subtitle.formatNotSupported",
        "Subtitles can be added as SubRip (srt), ASS, SSA, or WebVTT (vtt).");

    /// <summary>Gets the error for a downloaded subtitle that is empty, too large, or not text.</summary>
    public static Error ContentInvalid { get; } = Error.Validation(
        "subtitle.contentInvalid",
        "This is not a subtitle file: it is empty, larger than 8 MB, or not text.");

    /// <summary>Gets the error for a video that already has very many downloaded subtitles of one language.</summary>
    public static Error TooManyCopies { get; } = Error.Conflict(
        "subtitle.tooManyCopies",
        "This video already has too many subtitle files for this language. Remove some of them first.");

    /// <summary>Gets the error for a subtitle track that could not be read or converted.</summary>
    public static Error ConversionFailed { get; } = Error.Unexpected(
        "subtitle.conversionFailed",
        "The server could not read these subtitles. Try another subtitle track.");
}
