// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Stratos.MediaServer.Cli;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Cli;

/// <summary>The admin commands of the server binary (ADM-01), run against a data directory like <c>docker exec</c> does.</summary>
public sealed class CommandLineTests
{
    private const string NewPassword = "Plava-Kruska-2027!";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a word that is not a command starts the server, and that a command is recognised.</summary>
    [Fact]
    public void IsCommand_CommandAndOthers_TellsThemApart()
    {
        // Act + Assert
        CommandLine.IsCommand(["scan", "Filmovi"]).Should().BeTrue();
        CommandLine.IsCommand(["--Stratos:HttpPort=9000"]).Should().BeFalse();
        CommandLine.IsCommand([]).Should().BeFalse();
    }

    /// <summary>Verifies that an unknown shape of command prints the usage and returns 2.</summary>
    [Fact]
    public async Task RunAsync_WrongShape_PrintsUsage()
    {
        // Arrange
        using var error = new StringWriter();

        // Act
        var code = await CommandLine.RunAsync(["identity"], TextReader.Null, TextWriter.Null, error, interactive: false, Cancel);

        // Assert
        code.Should().Be(2);
        error.ToString().Should().Contain("Usage:");
    }

    /// <summary>Verifies that <c>identity show</c> prints the identifier and the public key of the data directory's server, nothing else.</summary>
    [Fact]
    public async Task RunAsync_IdentityShow_PrintsIdAndPublicKey()
    {
        // Arrange
        using var host = TestHost.Create();
        using var output = new StringWriter();

        // Act
        var code = await CommandLine.RunAsync(["identity", "show", $"--Stratos:DataDir={host.DataDir}"], TextReader.Null, output, TextWriter.Null, interactive: false, Cancel);
        var again = new StringWriter();
        await CommandLine.RunAsync(["identity", "show", $"--Stratos:DataDir={host.DataDir}"], TextReader.Null, again, TextWriter.Null, interactive: false, Cancel);

        // Assert
        code.Should().Be(0);
        output.ToString().Should().MatchRegex("Server ID:  [0-9a-f-]{36}").And.Contain("Public key: ");
        again.ToString().Should().Be(output.ToString(), "the identity survives from one process to the next");
    }

    /// <summary>Verifies that <c>plugins list</c> and <c>urls</c> answer from the configuration.</summary>
    [Fact]
    public async Task RunAsync_PluginsListAndUrls_PrintTheirLines()
    {
        // Arrange
        using var host = TestHost.Create();
        using var plugins = new StringWriter();
        using var urls = new StringWriter();
        var data = $"--Stratos:DataDir={host.DataDir}";

        // Act
        var listed = await CommandLine.RunAsync(["plugins", "list", data], TextReader.Null, plugins, TextWriter.Null, interactive: false, Cancel);
        var shown = await CommandLine.RunAsync(["urls", data, "--Stratos:HttpPort=8123"], TextReader.Null, urls, TextWriter.Null, interactive: false, Cancel);

        // Assert
        listed.Should().Be(0);
        plugins.ToString().Should().Contain("video").And.Contain("Enabled");
        shown.Should().Be(0);
        urls.ToString().Should().Contain("http://localhost:8123");
    }

    /// <summary>
    /// Verifies the reset: the new password signs in, the old one no longer does, the refresh token of an earlier sign-in
    /// stops working, and the password appears in neither output nor error.
    /// </summary>
    [Fact]
    public async Task RunAsync_ResetPassword_ChangesPasswordAndEndsSignIns()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var tokens = await running.SignInAsAdminAsync(Cancel);
        using var output = new StringWriter();
        using var error = new StringWriter();

        // Act
        var code = await CommandLine.RunAsync(
            ["admin", "reset-password", AdminSignIn.Email, "--password-stdin", $"--Stratos:DataDir={host.DataDir}"],
            new StringReader(NewPassword + Environment.NewLine), output, error, interactive: false, Cancel);
        using var oldSignIn = await SignInAsync(running, AdminSignIn.Password);
        using var newSignIn = await SignInAsync(running, NewPassword);
        using var refresh = await running.Client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(tokens.RefreshToken), StratosJson.Options, Cancel);

        // Assert
        code.Should().Be(0, error.ToString());
        oldSignIn.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        newSignIn.StatusCode.Should().Be(HttpStatusCode.OK);
        refresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (output.ToString() + error.ToString()).Should().NotContain(NewPassword).And.NotContain(AdminSignIn.Password);
    }

    /// <summary>Verifies that <c>scan</c> finds a library by name and scans it, and refuses a name that no library has.</summary>
    [Fact]
    public async Task RunAsync_Scan_ScansTheNamedLibrary()
    {
        // Arrange
        using var host = TestHost.Create();
        var folder = Path.Combine(host.DataDir, "media");
        Directory.CreateDirectory(Path.Combine(folder, "Dune (2021)"));
        await File.WriteAllTextAsync(Path.Combine(folder, "Dune (2021)", "Dune (2021).mkv"), "x", Cancel);
        await using (var running = await host.StartAsync(cancellationToken: Cancel))
        {
            await running.SignInAsAdminAsync(Cancel);
            using var created = await running.Client.PostAsJsonAsync(
                "/api/v1/libraries",
                new CreateLibraryRequest("Filmovi", Stratos.Sdk.MediaType.Video, [new LibraryRootDto(StorageKind.Local, folder)], Stratos.Sdk.Libraries.LibraryContent.Films),
                StratosJson.Options,
                Cancel);
            created.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        using var output = new StringWriter();
        using var error = new StringWriter();
        var data = $"--Stratos:DataDir={host.DataDir}";

        // Act
        var scanned = await CommandLine.RunAsync(["scan", "filmovi", data], TextReader.Null, output, error, interactive: false, Cancel);
        var missing = await CommandLine.RunAsync(["scan", "Glazba", data], TextReader.Null, output, error, interactive: false, Cancel);

        // Assert
        scanned.Should().Be(0, error.ToString());
        output.ToString().Should().Contain("Filmovi: 1 added");
        missing.Should().Be(1);
        error.ToString().Should().Contain("No library 'Glazba'").And.Contain("Filmovi");
    }

    /// <summary>Verifies that a data directory without a server, an unknown account, and a missing password change nothing.</summary>
    [Fact]
    public async Task RunAsync_ResetPasswordWrongTarget_Fails()
    {
        // Arrange
        using var host = TestHost.Create();
        await using (var running = await host.StartAsync(cancellationToken: Cancel))
        {
            await running.SignInAsAdminAsync(Cancel);
        }

        var empty = Path.Combine(Path.GetTempPath(), "stratos-tests", Guid.CreateVersion7().ToString("N"));
        using var error = new StringWriter();
        var data = $"--Stratos:DataDir={host.DataDir}";

        // Act
        var wrongPlace = await CommandLine.RunAsync(["admin", "reset-password", AdminSignIn.Email, "--password-stdin", $"--Stratos:DataDir={empty}"], new StringReader(NewPassword), TextWriter.Null, error, interactive: false, Cancel);
        var unknown = await CommandLine.RunAsync(["admin", "reset-password", "nitko@example.test", "--password-stdin", data], new StringReader(NewPassword), TextWriter.Null, error, interactive: false, Cancel);
        var noPassword = await CommandLine.RunAsync(["admin", "reset-password", AdminSignIn.Email, data], TextReader.Null, TextWriter.Null, error, interactive: false, Cancel);

        // Assert
        wrongPlace.Should().Be(1);
        Directory.Exists(empty).Should().BeFalse("a wrong data directory must not turn into an empty server");
        unknown.Should().Be(1);
        noPassword.Should().Be(2);
        error.ToString().Should().NotContain(NewPassword);
    }

    private static Task<HttpResponseMessage> SignInAsync(RunningHost running, string password) =>
        running.Client.PostAsJsonAsync(
            "/api/v1/auth/sign-in",
            new SignInRequest(AdminSignIn.Email, password, new DeviceInfoDto(Guid.CreateVersion7(), "Test", "Stratos tests", "1.0")),
            StratosJson.Options,
            Cancel);
}
