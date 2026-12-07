// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Video.Naming;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>The id and edition tags users put into names.</summary>
public sealed class NameTagsTests
{
    /// <summary>An id tag is taken out of the name and its provider and id are returned.</summary>
    /// <param name="name">The name with a tag.</param>
    /// <param name="cleaned">The expected name without the tag.</param>
    /// <param name="provider">The expected provider.</param>
    /// <param name="id">The expected id.</param>
    [Theory]
    [InlineData("The Matrix (1999) {tmdb-603}", "The Matrix (1999)", "tmdb", "603")]
    [InlineData("The Matrix (1999) {imdb-tt0133093}", "The Matrix (1999)", "imdb", "tt0133093")]
    [InlineData("Breaking Bad {tvdb-81189}", "Breaking Bad", "tvdb", "81189")]
    [InlineData("The Matrix (1999) [tmdbid-603]", "The Matrix (1999)", "tmdb", "603")]
    [InlineData("The Matrix (1999) [tmdbid=603]", "The Matrix (1999)", "tmdb", "603")]
    [InlineData("The Matrix (1999) [imdbid-tt0133093]", "The Matrix (1999)", "imdb", "tt0133093")]
    [InlineData("The Matrix {tmdb-603} (1999)", "The Matrix (1999)", "tmdb", "603")]
    [InlineData("The Matrix (1999) {TMDB-603}", "The Matrix (1999)", "tmdb", "603")]
    [InlineData("The Matrix (1999) { imdb = TT0133093 }", "The Matrix (1999)", "imdb", "tt0133093")]
    public void Extract_IdTag_ReturnsIdAndRemovesTag(string name, string cleaned, string provider, string id)
    {
        var result = NameTags.Extract(name);

        result.Name.Should().Be(cleaned);
        result.ExternalIds.Get(provider).Should().Be(id);
        result.ExternalIds.Values.Should().HaveCount(1);
        result.Edition.Should().BeNull();
    }

    /// <summary>Two tags in one name give two ids, and the first tag of a provider wins.</summary>
    [Fact]
    public void Extract_TwoTags_ReturnsBothIds()
    {
        var result = NameTags.Extract("Movie (2010) {tmdb-1} {imdb-tt0000001} {tmdb-2}");

        result.Name.Should().Be("Movie (2010)");
        result.ExternalIds.Tmdb.Should().Be("1");
        result.ExternalIds.Imdb.Should().Be("tt0000001");
    }

    /// <summary>A tag with a malformed id is not an id: it stays in the name and no id is returned.</summary>
    /// <param name="name">The name with a malformed tag.</param>
    [Theory]
    [InlineData("Movie (2010) {imdb-123}")]
    [InlineData("Movie (2010) {imdb-tt}")]
    [InlineData("Movie (2010) {tmdb-tt123}")]
    [InlineData("Movie (2010) {tmdb-abc}")]
    [InlineData("Movie (2010) {tmdb-}")]
    [InlineData("Movie (2010) {anidb-123}")]
    public void Extract_MalformedTag_IsIgnored(string name)
    {
        var result = NameTags.Extract(name);

        result.Name.Should().Be(name);
        result.ExternalIds.Values.Should().BeEmpty();
    }

    /// <summary>An edition tag gives the edition and is removed from the name.</summary>
    [Fact]
    public void Extract_EditionTag_ReturnsEdition()
    {
        var result = NameTags.Extract("Blade Runner (1982) {edition-Director's Cut}");

        result.Name.Should().Be("Blade Runner (1982)");
        result.Edition.Should().Be("Director's Cut");
    }

    /// <summary>A name without tags comes back unchanged.</summary>
    [Fact]
    public void Extract_NoTags_ReturnsNameUnchanged()
    {
        var result = NameTags.Extract("Plain Name (2000)");

        result.Name.Should().Be("Plain Name (2000)");
        result.ExternalIds.Values.Should().BeEmpty();
        result.Edition.Should().BeNull();
    }
}
