// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Subtitles;

namespace Stratos.Core.Tests.Subtitles;

/// <summary>Tests for <see cref="LanguageCodes.NormalizeForFileName(string?)"/>.</summary>
public sealed class LanguageCodesTests
{
    /// <summary>Verifies that a known language, with at most a region, is read.</summary>
    /// <param name="word">What a provider names.</param>
    /// <param name="expected">The code that goes into the file name.</param>
    [Theory]
    [InlineData("hr", "hrv")]
    [InlineData("Croatian", "hrv")]
    [InlineData("pt-BR", "por-br")]
    [InlineData("es-419", "spa-419")]
    public void NormalizeForFileName_KnownLanguageWithRegion_IsRead(string word, string expected) =>
        LanguageCodes.NormalizeForFileName(word).Should().Be(expected);

    /// <summary>Verifies that scripts, variants, free text, and an unknown language are refused.</summary>
    /// <param name="word">What a provider names.</param>
    [Theory]
    [InlineData("zh-Hans")]
    [InlineData("en-x-whatever-and-a-very-long-tail")]
    [InlineData("pt-BRA")]
    [InlineData("pt-B")]
    [InlineData("pt-12")]
    [InlineData("pt-")]
    [InlineData("pt-BR-")]
    [InlineData("zz-BR")]
    [InlineData("")]
    [InlineData(null)]
    public void NormalizeForFileName_ScriptVariantOrUnknown_IsRefused(string? word) =>
        LanguageCodes.NormalizeForFileName(word).Should().BeNull();
}
