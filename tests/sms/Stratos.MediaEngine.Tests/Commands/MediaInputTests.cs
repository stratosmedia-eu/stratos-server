// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Commands;

namespace Stratos.MediaEngine.Tests.Commands;

/// <summary>Tests that a <see cref="MediaInput"/> can only be an absolute file path or a loopback http URL (D-11).</summary>
public sealed class MediaInputTests
{
    private static readonly string Root = Path.GetFullPath(Path.GetTempPath());

    /// <summary>Verifies that a file input reaches FFmpeg through the file protocol and may only use that protocol.</summary>
    [Fact]
    public void FromFile_AbsolutePath_UsesFileProtocolOnly()
    {
        // Arrange
        var path = Path.Combine(Root, "-y movie.mkv");

        // Act
        var input = MediaInput.FromFile(path);

        // Assert
        input.Kind.Should().Be(MediaInputKind.File);
        input.Argument.Should().Be("file:" + path);
        input.AllowedProtocols.Should().Be("file");
        input.Secret.Should().BeNull();
    }

    /// <summary>Verifies that relative paths, which could start with <c>-</c> and be read as an option, are refused.</summary>
    /// <param name="path">A path that is not fully qualified.</param>
    [Theory]
    [InlineData("-i")]
    [InlineData("-y movie.mkv")]
    [InlineData("movies/film.mkv")]
    [InlineData("./film.mkv")]
    public void FromFile_RelativePath_Throws(string path)
    {
        // Act
        var act = () => MediaInput.FromFile(path);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    /// <summary>Verifies that a NUL character, which the operating system would cut the argument at, is refused.</summary>
    [Fact]
    public void FromFile_NulCharacter_Throws()
    {
        // Act
        var act = () => MediaInput.FromFile(Path.Combine(Root, "a\0b.mkv"));

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    /// <summary>Verifies that loopback addresses of both families are accepted, limited to http, and that the query is the secret.</summary>
    /// <param name="url">A loopback URL with a token.</param>
    [Theory]
    [InlineData("http://127.0.0.1:8096/internal/media/1?token=abc123")]
    [InlineData("http://127.10.20.30:5000/internal/media/1?token=abc123")]
    [InlineData("http://[::1]:5000/internal/media/1?token=abc123")]
    public void FromLoopbackUrl_LoopbackAddress_ReturnsHttpInputWithSecret(string url)
    {
        // Act
        var input = MediaInput.FromLoopbackUrl(new Uri(url));

        // Assert
        input.Kind.Should().Be(MediaInputKind.LoopbackHttp);
        input.Argument.Should().Be(url);
        input.AllowedProtocols.Should().Be("http,tcp");
        input.Secret.Should().Be("token=abc123");
        input.ToString().Should().NotContain("abc123");
    }

    /// <summary>Verifies that every URL that could reach another host, or carry credentials, is refused.</summary>
    /// <param name="url">A URL that is not a plain loopback http URL.</param>
    [Theory]
    [InlineData("http://localhost:5000/media")]
    [InlineData("http://192.168.1.10:5000/media")]
    [InlineData("http://10.0.0.1/media")]
    [InlineData("http://0.0.0.0:5000/media")]
    [InlineData("http://example.com/media")]
    [InlineData("http://[::ffff:8.8.8.8]/media")]
    [InlineData("https://127.0.0.1:5000/media")]
    [InlineData("ftp://127.0.0.1/media")]
    [InlineData("file:///etc/passwd")]
    [InlineData("http://user:pass@127.0.0.1:5000/media")]
    [InlineData("http://127.0.0.1:5000/media#part")]
    public void FromLoopbackUrl_NotLoopbackHttp_Throws(string url)
    {
        // Act
        var act = () => MediaInput.FromLoopbackUrl(new Uri(url));

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    /// <summary>Verifies that a relative URL is refused.</summary>
    [Fact]
    public void FromLoopbackUrl_RelativeUrl_Throws()
    {
        // Act
        var act = () => MediaInput.FromLoopbackUrl(new Uri("/media/1", UriKind.Relative));

        // Assert
        act.Should().Throw<ArgumentException>();
    }
}
