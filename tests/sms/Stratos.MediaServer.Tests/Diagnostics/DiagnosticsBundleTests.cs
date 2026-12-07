// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using Stratos.MediaServer.Cli;
using Stratos.MediaServer.Diagnostics;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Diagnostics;

/// <summary>The diagnostics bundle (ADM-02): it helps support and carries no secret.</summary>
public sealed class DiagnosticsBundleTests
{
    private static readonly string[] _secrets =
    [
        "SECRET_SETTING_PW_789",
        "SECRET_KEYED_VALUE_321",
        "SECRET_URL_PW_654",
        "SECRET_BEARER_TOKEN_987",
        "SECRET_API_KEY_123",
        "SECRET_LOG_PW_456",
        "SECRET_IDENTITY_BYTES",
        "SECRET_STORED_CREDENTIALS",
        "SECRET_ENV_FILE_VALUE",
        "someone@example.test",
    ];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a bundle of a server full of seeded secrets holds none of them, no private file, and no folder name.</summary>
    [Fact]
    public async Task RunAsync_DiagExport_ContainsNoSeededSecret()
    {
        // Arrange
        // The settings of the server come from its environment, so the command gets the same ones.
        string[] settings =
        [
            "--Stratos:Mail:Password=SECRET_SETTING_PW_789",
            "--Plugins:video:Tmdb:ApiKey=SECRET_KEYED_VALUE_321",
            "--Stratos:Mirror:Url=smb://nas-user:SECRET_URL_PW_654@192.168.7.9/share",
            "--Stratos:Mirror:Folder=/home/somebody/private/place",
        ];
        using var host = TestHost.Create(settings);
        var media = Path.Combine(host.DataDir, "media");
        Directory.CreateDirectory(media);
        await using (var running = await host.StartAsync(cancellationToken: Cancel))
        {
            await running.SignInAsAdminAsync(Cancel);
            using var created = await running.Client.PostAsJsonAsync(
                "/api/v1/libraries",
                new CreateLibraryRequest("Filmovi", Stratos.Sdk.MediaType.Video, [new LibraryRootDto(StorageKind.Local, media)], Stratos.Sdk.Libraries.LibraryContent.Films),
                StratosJson.Options,
                Cancel);
            created.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        Directory.CreateDirectory(Path.Combine(host.DataDir, "storage-credentials"));
        await File.WriteAllTextAsync(Path.Combine(host.DataDir, "storage-credentials", "a.bin"), "SECRET_STORED_CREDENTIALS", Cancel);
        await File.WriteAllTextAsync(Path.Combine(host.DataDir, "secrets.env"), "TMDB=SECRET_ENV_FILE_VALUE", Cancel);
        await File.WriteAllTextAsync(Path.Combine(host.DataDir, "identity", "extra.key"), "SECRET_IDENTITY_BYTES", Cancel);
        Directory.CreateDirectory(Path.Combine(host.DataDir, "logs"));
        await File.WriteAllLinesAsync(
            Path.Combine(host.DataDir, "logs", "stratos-29990101.log"),
            [
                $$"""{"@t":"2026-10-17T08:00:00Z","@mt":"Authorization: Bearer SECRET_BEARER_TOKEN_987 from someone@example.test"}""",
                $$"""{"@mt":"GET /Items?api_key=SECRET_API_KEY_123&limit=5 from 192.168.7.44"}""",
                $$"""{"@mt":"Sign-in failed, password=SECRET_LOG_PW_456, file {{host.DataDir}}/media/x.mkv"}""",
            ],
            Cancel);
        var bundle = Path.Combine(host.DataDir, "bundle.zip");
        using var output = new StringWriter();
        using var error = new StringWriter();

        // Act
        var code = await CommandLine.RunAsync(["diag", "export", bundle, $"--Stratos:DataDir={host.DataDir}", .. settings], TextReader.Null, output, error, interactive: false, Cancel);

        // Assert
        code.Should().Be(0, error.ToString());
        using var zip = ZipFile.OpenRead(bundle);
        zip.Entries.Select(entry => entry.FullName).Should().OnlyContain(name => name == "summary.txt" || name == "configuration.txt" || name.StartsWith("logs/", StringComparison.Ordinal));
        var all = string.Join('\n', zip.Entries.Select(entry =>
        {
            using var reader = new StreamReader(entry.Open());
            return entry.FullName + "\n" + reader.ReadToEnd();
        }));
        foreach (var secret in _secrets)
        {
            all.Should().NotContain(secret);
        }

        all.Should().NotContain(host.DataDir).And.NotContain("/home/somebody").And.NotContain("192.168.7.44");
        all.Should().Contain("Stratos:Mail:Password = ***").And.Contain("Plugins:video:Tmdb:ApiKey = ***").And.Contain("Stratos:Mirror:Folder = <path>").And.Contain("Filmovi").And.Contain("<root 1>").And.Contain("Server version:").And.Contain("video");
        all.Should().Contain("stratos-29990101.log").And.Contain("api_key=***").And.Contain("192.168.x.x");
    }

    /// <summary>Verifies the redaction rules one by one.</summary>
    /// <param name="input">A text with a secret.</param>
    /// <param name="forbidden">What must be gone.</param>
    [Theory]
    [InlineData("GET /Videos/1/stream?api_key=abc123def456&static=true", "abc123def456")]
    [InlineData("X-Emby-Token: abc123def456", "abc123def456")]
    [InlineData("""{"Password":"hunter22hunter","x":1}""", "hunter22hunter")]
    [InlineData("connect smb://user:pa55w0rd@nas/share", "pa55w0rd")]
    [InlineData("eyJhbGciOiJFZERTQSJ9.eyJzdWIiOiIxMjMifQ.c2lnbmF0dXJl", "eyJzdWIi")]
    [InlineData("mail to marko@example.test failed", "marko@example.test")]
    [InlineData("client 10.20.30.40 asked", "30.40")]
    [InlineData("opening /home/marko/media/film.mkv", "/home/marko")]
    public void Redact_Secret_IsRemoved(string input, string forbidden)
    {
        // Arrange
        var redactor = new Redactor([("/home/marko", "<home>")]);

        // Act
        var result = redactor.Redact(input);

        // Assert
        result.Should().NotContain(forbidden);
    }

    /// <summary>Verifies which configuration keys count as secrets, and that an ordinary key does not.</summary>
    /// <param name="key">The configuration key.</param>
    /// <param name="secret">Whether it is masked.</param>
    [Theory]
    [InlineData("Plugins:video:Tmdb:ApiKey", true)]
    [InlineData("Database:ConnectionString", true)]
    [InlineData("Stratos:Mail:Password", true)]
    [InlineData("Stratos:TestAccounts:0:Password", true)]
    [InlineData("Stratos:HttpPort", false)]
    [InlineData("Stratos:ServerName", false)]
    [InlineData("Plugins:video:Enabled", false)]
    public void IsSecretKey_Key_IsDecidedByItsName(string key, bool secret) => Redactor.IsSecretKey(key).Should().Be(secret);
}
