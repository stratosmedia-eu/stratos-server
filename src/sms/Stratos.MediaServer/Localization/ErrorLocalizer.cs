// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.MediaServer.Localization;

/// <summary>Writes the title and the explanation of an error response in the language of the request (I18N-04).</summary>
/// <param name="catalogue">The strings.</param>
/// <remarks>
/// English responses keep the text the code gave the error (it can carry details the catalogue's sentence leaves out); other
/// languages take <c>error.&lt;code&gt;</c> and <c>common.problem.&lt;kind&gt;</c> from the catalogue, and fall back to the
/// English text for what is not translated. The <c>code</c> and the <c>type</c> of the response never change with the language.
/// </remarks>
internal sealed class ErrorLocalizer(MessageCatalogue catalogue)
{
    /// <summary>Gets the language of a request.</summary>
    /// <param name="acceptLanguage">The <c>Accept-Language</c> header.</param>
    /// <returns>A tag from the catalogue; English when none of the person's languages is there.</returns>
    public string GetLanguage(string? acceptLanguage) => RequestLanguage.Choose(acceptLanguage, catalogue.Languages);

    /// <summary>Finds the title of an error kind.</summary>
    /// <param name="language">The language of the response.</param>
    /// <param name="kind">The kind of the error.</param>
    /// <returns>The title, or <c>null</c> for English or when the language has none (the caller keeps its own).</returns>
    public string? Title(string language, ErrorKind kind) =>
        IsSource(language) ? null : catalogue.Find(language, "common.problem." + char.ToLowerInvariant(kind.ToString()[0]) + kind.ToString()[1..]);

    /// <summary>Finds the explanation of an error.</summary>
    /// <param name="language">The language of the response.</param>
    /// <param name="code">The error code, such as <c>library.notFound</c>.</param>
    /// <param name="values">The facts of the error (a count) that the sentence uses.</param>
    /// <returns>The explanation, or <c>null</c> for English or when the language has none (the caller keeps its own).</returns>
    public string? Detail(string language, string code, IReadOnlyDictionary<string, object>? values)
    {
        if (IsSource(language) || catalogue.Find(language, "error." + code) is not { } pattern)
        {
            return null;
        }

        return IcuMessage.Format(pattern, language, values);
    }

    private static bool IsSource(string language) => language.Equals(MessageCatalogue.Source, StringComparison.OrdinalIgnoreCase);
}
