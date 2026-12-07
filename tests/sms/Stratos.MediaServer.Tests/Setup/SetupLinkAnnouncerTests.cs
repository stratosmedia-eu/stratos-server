// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stratos.MediaServer.Identity;
using Stratos.MediaServer.Setup;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Setup;

/// <summary>Tests which address the setup QR code points at (AUTH-08.2) and when the server writes it to the log (AUTH-08.3).</summary>
public sealed class SetupLinkAnnouncerTests
{
    private const string PublicUrl = "https://media.example.test";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies the order of the addresses: the configured public address, else the first home-network address, else none.</summary>
    /// <param name="publicUrl">The <c>Stratos:PublicUrl</c> setting.</param>
    /// <param name="local">The home-network addresses, separated by spaces.</param>
    /// <param name="expected">The address of the QR code, or <c>null</c> for no QR code.</param>
    [Theory]
    [InlineData("https://media.example.org/", "http://192.168.1.20:8790", "https://media.example.org")]
    [InlineData("https://media.example.org", "http://172.18.0.5:8790", "https://media.example.org")]
    [InlineData("", "http://192.168.1.20:8790 http://[fd00::20]:8790", "http://192.168.1.20:8790")]
    [InlineData("", "http://[fd00::20]:8790", "http://[fd00::20]:8790")]
    [InlineData("", "", null)]
    public void ChooseAddress_Settings_FollowsTheOrder(string publicUrl, string local, string? expected)
    {
        // Act
        var address = SetupLinkAnnouncer.ChooseAddress(publicUrl, local.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        // Assert
        address.Should().Be(expected);
    }

    /// <summary>
    /// Verifies that a server without an account writes the QR code under the setup-code line, that it decodes to the
    /// link with the server's address, ID, key, and this start's code, and that a server with an account writes none.
    /// </summary>
    [Fact]
    public async Task AnnounceSetupAsync_BeforeAndAfterTheFirstAccount_WritesTheQrCodeOnlyBefore()
    {
        // Arrange
        using var host = TestHost.Create($"--Stratos:PublicUrl={PublicUrl}");
        using var logs = new CollectingLoggerProvider();
        host.Builder.Logging.AddProvider(logs);
        await using var running = await StartMigratedAsync(host);
        var identity = running.App.Services.GetRequiredService<IServerIdentity>();
        var code = running.App.Services.GetRequiredService<SetupCode>();

        // Act
        await StratosHost.AnnounceSetupAsync(running.App, Cancel);
        var expected = SetupLink.Create(PublicUrl, identity.Id, identity.PublicKey, code.Code).Format();
        (await running.Client.PostAsJsonAsync("/api/v1/setup/admin", Request(), StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.Created);
        await StratosHost.AnnounceSetupAsync(running.App, Cancel);

        // Assert
        string?[] categories = [typeof(SetupCode).FullName, typeof(SetupLinkAnnouncer).FullName];
        var entries = logs.Entries.Where(entry => categories.Contains(entry.Category)).ToArray();
        entries.Select(entry => entry.Category).Should().Equal(typeof(SetupCode).FullName, typeof(SetupLinkAnnouncer).FullName);
        var drawing = entries[1].Message[(entries[1].Message.IndexOf(Environment.NewLine, StringComparison.Ordinal) + Environment.NewLine.Length)..];
        BlockQrDecoder.Decode(drawing).Should().Be(expected);
        entries[1].Level.Should().Be(LogLevel.Warning);
    }

    /// <summary>Verifies that every start draws a new QR code, because every start has a new setup code.</summary>
    [Fact]
    public async Task Announce_NewStart_DrawsANewCode()
    {
        // Arrange
        var drawings = new List<string?>();
        for (var start = 0; start < 2; start++)
        {
            using var host = TestHost.Create($"--Stratos:PublicUrl={PublicUrl}");
            using var logs = new CollectingLoggerProvider();
            host.Builder.Logging.AddProvider(logs);
            await using var running = await StartMigratedAsync(host);

            // Act
            await StratosHost.AnnounceSetupAsync(running.App, Cancel);
            var message = logs.Entries.Single(entry => entry.Category == typeof(SetupLinkAnnouncer).FullName).Message;
            drawings.Add(BlockQrDecoder.Decode(message[(message.IndexOf(Environment.NewLine, StringComparison.Ordinal) + Environment.NewLine.Length)..]));
        }

        // Assert
        drawings.Should().OnlyHaveUniqueItems().And.AllSatisfy(link => SetupLink.TryParse(link, out _).Should().BeTrue());
    }

    /// <summary>Verifies that a server that knows no address a phone reaches writes no QR code but a line that says why.</summary>
    [Fact]
    public async Task Announce_NoAddress_WritesTheReasonAndNoQrCode()
    {
        // Arrange
        using var host = TestHost.Create();
        using var logs = new CollectingLoggerProvider();
        host.Builder.Logging.AddProvider(logs);
        await using var running = await StartMigratedAsync(host);
        var announcer = running.App.Services.GetRequiredService<SetupLinkAnnouncer>();

        // Act
        announcer.Announce(running.App.Services.GetRequiredService<SetupCode>().Code, []);

        // Assert
        var entry = logs.Entries.Should().ContainSingle(each => each.Category == typeof(SetupLinkAnnouncer).FullName).Subject;
        entry.Message.Should().Contain("Stratos:PublicUrl").And.NotContain("█");
    }

    private static SetupAdminRequest Request() =>
        new("ana@example.test", "Zelena-Jabuka-2026!", "Ana", "Europe/Zagreb", TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "hr", "en-GB");

    private static async Task<RunningHost> StartMigratedAsync(TestHost host)
    {
        var running = await host.StartAsync(cancellationToken: Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);
        return running;
    }
}
