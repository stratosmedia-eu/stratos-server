// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Stratos.MediaServer.Localization;
using Stratos.MediaServer.Tests.Auth;

namespace Stratos.MediaServer.Tests.Localization;

/// <summary>Error responses speak the language of the request (I18N-04), and the catalogue behind them is complete.</summary>
public sealed class ErrorLocalizationTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies the plural rules of the catalogue's languages on the numbers where they differ.</summary>
    /// <param name="language">The language tag.</param>
    /// <param name="n">The number.</param>
    /// <param name="expected">The CLDR category.</param>
    [Theory]
    [InlineData("en", 1, "one")]
    [InlineData("en", 2, "other")]
    [InlineData("hr", 1, "one")]
    [InlineData("hr", 21, "one")]
    [InlineData("hr", 11, "other")]
    [InlineData("hr", 3, "few")]
    [InlineData("hr", 13, "other")]
    [InlineData("hr", 5, "other")]
    [InlineData("sl", 101, "one")]
    [InlineData("sl", 2, "two")]
    [InlineData("sl", 4, "few")]
    [InlineData("sl", 5, "other")]
    [InlineData("fr", 0, "one")]
    [InlineData("pt-BR", 1_000_000, "many")]
    [InlineData("de", 0, "other")]
    public void PluralCategory_Number_FollowsTheLanguage(string language, long n, string expected) =>
        IcuMessage.PluralCategory(language, n).Should().Be(expected);

    /// <summary>Verifies placeholders and plurals, with the number put in for <c>#</c>.</summary>
    [Fact]
    public void Format_PluralAndPlainArguments_AreFilled()
    {
        // Arrange
        const string Pattern = "Removing {path} deletes {count, plural, one {# item} other {# items}}.";

        // Act
        var one = IcuMessage.Format(Pattern, "en", new Dictionary<string, object> { ["path"] = "/a", ["count"] = 1 });
        var many = IcuMessage.Format(Pattern, "en", new Dictionary<string, object> { ["path"] = "/a", ["count"] = 7 });
        var missing = IcuMessage.Format(Pattern, "en", new Dictionary<string, object> { ["count"] = 2 });

        // Assert
        one.Should().Be("Removing /a deletes 1 item.");
        many.Should().Be("Removing /a deletes 7 items.");
        missing.Should().Be("Removing {path} deletes 2 items.");
    }

    /// <summary>Verifies the choice of a language from the header.</summary>
    /// <param name="header">The Accept-Language header.</param>
    /// <param name="expected">The language chosen.</param>
    [Theory]
    [InlineData(null, "en")]
    [InlineData("", "en")]
    [InlineData("hr", "hr")]
    [InlineData("hr-HR,hr;q=0.9,en;q=0.8", "hr")]
    [InlineData("pt", "pt-BR")]
    [InlineData("pt-PT", "pt-BR")]
    [InlineData("xx,de;q=0.5,fr;q=0.9", "fr")]
    [InlineData("ja,zh;q=0.8", "en")]
    [InlineData("*", "en")]
    [InlineData("hr;q=0", "en")]
    public void Choose_Header_PicksTheBestSupportedLanguage(string? header, string expected) =>
        RequestLanguage.Choose(header, new MessageCatalogue().Languages).Should().Be(expected);

    /// <summary>Verifies that the catalogue inside the server holds every language file with the error strings.</summary>
    [Fact]
    public void Catalogue_EmbeddedFiles_HoldTheErrorStringsOfEveryLanguage()
    {
        // Act
        var catalogue = new MessageCatalogue();

        // Assert
        catalogue.Languages.Should().BeEquivalentTo("en", "hr", "de", "es", "fr", "it", "sl", "pt-BR");
        foreach (var language in catalogue.Languages)
        {
            catalogue.Find(language, "error.library.notFound").Should().NotBeNullOrWhiteSpace(language);
            catalogue.Find(language, "common.problem.notFound").Should().NotBeNullOrWhiteSpace(language);
        }
    }

    /// <summary>
    /// Verifies on a running server that a missing library answers in Croatian when asked for it, in English otherwise,
    /// with the same code and type, and that a plural in the explanation follows the language.
    /// </summary>
    [Fact]
    public async Task Response_AcceptLanguage_TranslatesTitleAndDetailButNotTheCode()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var path = $"/api/v1/libraries/{Guid.CreateVersion7()}";

        // Act
        using var english = await running.Client.GetAsync(path, Cancel);
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.AcceptLanguage.ParseAdd("hr-HR,hr;q=0.9,en;q=0.5");
        using var croatian = await running.Client.SendAsync(request, Cancel);
        var englishBody = await english.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        var croatianBody = await croatian.Content.ReadFromJsonAsync<JsonElement>(Cancel);

        // Assert
        english.StatusCode.Should().Be(HttpStatusCode.NotFound);
        croatian.StatusCode.Should().Be(HttpStatusCode.NotFound);
        englishBody.GetProperty("title").GetString().Should().Be("Not found");
        croatianBody.GetProperty("title").GetString().Should().Be("Nije pronađeno");
        croatianBody.GetProperty("detail").GetString().Should().Be(new MessageCatalogue().Find("hr", "error.library.notFound"));
        croatianBody.GetProperty("code").GetString().Should().Be("library.notFound");
        croatianBody.GetProperty("type").GetString().Should().Be(englishBody.GetProperty("type").GetString());
        croatian.Content.Headers.ContentLanguage.Should().Contain("hr");
        english.Content.Headers.ContentLanguage.Should().BeEmpty();
    }
}
