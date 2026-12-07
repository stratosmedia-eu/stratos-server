// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Stratos.Core.Audit;
using Stratos.Core.Server;
using Stratos.MediaServer.Health;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.Security;
using Stratos.MediaServer.Tests.Auth;
using Stratos.MediaServer.Tests.Identity;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Security;

/// <summary>Minimal disclosure, scanner traps and temporary blocks (SEC-08.1 to SEC-08.3, D-25).</summary>
public sealed class ScannerTrapTests
{
    private const string TrustLoopback = "--Stratos:Network:TrustedProxies:0=127.0.0.1";
    private const string NoTarpit = "--Stratos:Security:Scanners:TarpitSeconds=0";
    private const string Public = "/api/v1/system/capabilities";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Verifies SEC-08.1: a path nothing answers gets the same plain 404 everywhere, with no software named.</summary>
    [Theory]
    [InlineData("/no-such-page")]
    [InlineData("/api/v1/no-such-route")]
    [InlineData("/Users/nobody/Whatever")]
    public async Task Get_UnknownPath_AnswersOnePlain404WithoutServerHeaders(string path)
    {
        // Arrange
        using var host = TestHost.Create(NoTarpit);
        await using var running = await host.StartAsync(cancellationToken: Ct);

        // Act
        using var response = await running.Client.GetAsync(path, Ct);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Be("Not Found");
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/plain");
        response.Headers.Contains("Server").Should().BeFalse();
        response.Headers.Contains("X-Powered-By").Should().BeFalse();
    }

    /// <summary>Verifies SEC-08.1: the real server sends no Server header.</summary>
    [Fact]
    public async Task Get_AnyPath_RealListenerSendsNoServerHeader()
    {
        // Arrange
        using var host = TestHost.Create(NoTarpit);
        await using var running = await host.StartAsync(cancellationToken: Ct);

        // Act
        using var response = await running.Client.GetAsync(Public, Ct);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.Contains("Server").Should().BeFalse();
    }

    /// <summary>Verifies SEC-08.2 and SEC-08.3: a caller outside the home network that probes is blocked; others are not.</summary>
    [Fact]
    public async Task Get_ProbePathFromOutside_BlocksThatCallerOnly()
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback, NoTarpit);
        await using var running = await host.StartAsync(cancellationToken: Ct);
        using var scanner = Outside(running, "203.0.113.9");
        using var neighbour = Outside(running, "203.0.113.10");

        // Act
        using var probe = await scanner.GetAsync("/.env", Ct);
        using var scannerAfter = await scanner.GetAsync(Public, Ct);
        using var neighbourAfter = await neighbour.GetAsync(Public, Ct);

        // Assert
        probe.StatusCode.Should().Be(HttpStatusCode.NotFound);
        scannerAfter.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await scannerAfter.Content.ReadAsStringAsync(Ct)).Should().Be("Not Found");
        neighbourAfter.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies the probe list matches below a folder and by name, ignoring case, and never a look-alike.</summary>
    [Theory]
    [InlineData("/.git/config", true)]
    [InlineData("/WP-LOGIN.PHP", true)]
    [InlineData("/vendor/phpunit/src/Util/PHP/eval-stdin.php", true)]
    [InlineData("/.gitignore-not-a-probe", false)]
    [InlineData("/api/v1/system/capabilities", false)]
    public async Task Get_Path_IsATrapOnlyWhenItMatches(string path, bool trapped)
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback, NoTarpit);
        await using var running = await host.StartAsync(cancellationToken: Ct);
        using var caller = Outside(running, "203.0.113.20");

        // Act
        using var first = await caller.GetAsync(path, Ct);
        using var after = await caller.GetAsync(Public, Ct);

        // Assert
        after.StatusCode.Should().Be(trapped ? HttpStatusCode.NotFound : HttpStatusCode.OK);
        _ = first;
    }

    /// <summary>Verifies SEC-08.3: the home network (here: the machine itself) is never blocked, whatever it requests.</summary>
    [Fact]
    public async Task Get_ProbePathFromHomeNetwork_NeverBlocks()
    {
        // Arrange
        using var host = TestHost.Create(NoTarpit);
        await using var running = await host.StartAsync(cancellationToken: Ct);

        // Act
        using var probe = await running.Client.GetAsync("/.env", Ct);
        using var after = await running.Client.GetAsync(Public, Ct);

        // Assert
        probe.StatusCode.Should().Be(HttpStatusCode.NotFound);
        after.StatusCode.Should().Be(HttpStatusCode.OK);
        running.App.Services.GetRequiredService<ScannerBlockList>().List().Should().BeEmpty();
    }

    /// <summary>Verifies SEC-08.2: a trapped request is held for the configured time.</summary>
    [Fact]
    public async Task Get_ProbePath_IsHeldForTheTarpitTime()
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback, "--Stratos:Security:Scanners:TarpitSeconds=1");
        await using var running = await host.StartAsync(cancellationToken: Ct);
        using var caller = Outside(running, "203.0.113.30");
        var watch = Stopwatch.StartNew();

        // Act
        using var response = await caller.GetAsync("/phpmyadmin/index.php", Ct);

        // Assert
        watch.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(900));
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies SEC-08.3: a block ends after its time.</summary>
    [Fact]
    public async Task Get_AfterTheBlockTime_CallerIsServedAgain()
    {
        // Arrange
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero));
        using var host = TestHost.Create(TrustLoopback, NoTarpit);
        host.Builder.Services.AddSingleton<TimeProvider>(clock);
        await using var running = await host.StartAsync(cancellationToken: Ct);
        using var caller = Outside(running, "203.0.113.40");
        using var probe = await caller.GetAsync("/.env", Ct);

        // Act
        using var during = await caller.GetAsync(Public, Ct);
        clock.Advance(TimeSpan.FromDays(2));
        using var stillBlocked = await caller.GetAsync(Public, Ct);
        clock.Advance(TimeSpan.FromDays(2));
        using var after = await caller.GetAsync(Public, Ct);

        // Assert
        during.StatusCode.Should().Be(HttpStatusCode.NotFound);
        stillBlocked.StatusCode.Should().Be(HttpStatusCode.NotFound);
        after.StatusCode.Should().Be(HttpStatusCode.OK);
        _ = probe;
    }

    /// <summary>Verifies SEC-08.3: running into the sign-in rate limit from outside blocks the caller as well.</summary>
    [Fact]
    public async Task Post_SignInPastTheRateLimit_BlocksTheCaller()
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback, NoTarpit, "--Stratos:Security:RemoteAuthPermitPerMinute=2");
        await using var running = await host.StartAsync(cancellationToken: Ct);
        using var caller = Outside(running, "203.0.113.50");
        var statuses = new List<HttpStatusCode>();

        // Act
        for (var i = 0; i < 5; i++)
        {
            using var attempt = await caller.PostAsJsonAsync("/api/v1/auth/sign-in", new { }, Ct);
            statuses.Add(attempt.StatusCode);
        }

        using var after = await caller.GetAsync(Public, Ct);

        // Assert
        statuses.Should().Contain(HttpStatusCode.TooManyRequests);
        after.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies D-25: the list shows no address, ids change with the day's salt and differ per server, and exempt callers are skipped.</summary>
    [Fact]
    public void Flag_Caller_StoresNoAddressAndSaltsPerDayAndServer()
    {
        // Arrange
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero));
        var first = NewList(clock);
        var second = NewList(clock);
        var caller = Context("203.0.113.77", local: false);

        // Act
        first.Flag(caller, "trap");
        second.Flag(caller, "trap");
        clock.Advance(TimeSpan.FromDays(1));
        first.Flag(caller, "trap");
        var firstList = first.List();

        // Assert
        firstList.Should().HaveCount(2);
        firstList.Select(each => each.Id).Distinct().Should().HaveCount(2);
        firstList.Select(each => each.Id).Should().NotContain(second.List()[0].Id);
        firstList.Should().OnlyContain(each => each.Id.Length == 12 && !each.ToString()!.Contains("203.0.113.77", StringComparison.Ordinal));
        first.IsBlocked(caller).Should().BeTrue();
    }

    /// <summary>Verifies SEC-08.3: the home network, the machine itself, a trusted proxy and an unknown address cannot be blocked.</summary>
    [Theory]
    [InlineData("192.168.1.20", true)]
    [InlineData("10.0.0.5", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData(null, false)]
    [InlineData("198.51.100.2", false)]
    public void Flag_ExemptCaller_IsNotBlocked(string? address, bool local)
    {
        // Arrange
        var list = NewList(new ManualTimeProvider(DateTimeOffset.UnixEpoch), trusted: ["198.51.100.2"]);
        var caller = Context(address, local);

        // Act
        var flagged = list.Flag(caller, "trap");

        // Assert
        flagged.Should().BeFalse();
        list.IsBlocked(caller).Should().BeFalse();
        list.List().Should().BeEmpty();
    }

    /// <summary>Verifies SEC-08.3: a server admin lists the blocks and clears one or all of them.</summary>
    [Fact]
    public async Task Admin_ListAndClear_ShowsAndEndsBlocks()
    {
        // Arrange
        using var host = TestHost.Create(NoTarpit);
        await using var running = await host.StartAsync(cancellationToken: Ct);
        await running.SignInAsAdminAsync(Ct);
        var blocks = running.App.Services.GetRequiredService<ScannerBlockList>();
        var scanner = Context("203.0.113.60", local: false);
        blocks.Flag(scanner, "trap");

        // Act
        var listed = await running.Client.GetFromJsonAsync<ScannerBlockDto[]>("/api/v1/system/blocks", StratosJson.Options, Ct);
        using var cleared = await running.Client.DeleteAsync($"/api/v1/system/blocks/{listed![0].Key}", Ct);
        using var missing = await running.Client.DeleteAsync($"/api/v1/system/blocks/{listed[0].Key}", Ct);
        var stillBlocked = blocks.IsBlocked(scanner);

        // Assert
        listed.Should().ContainSingle().Which.Reason.Should().Be("trap");
        cleared.StatusCode.Should().Be(HttpStatusCode.NoContent);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        stillBlocked.Should().BeFalse();
    }

    /// <summary>Verifies the owner's rule: block days 0 means until removed, so the block outlasts any time and is listed without an end.</summary>
    [Fact]
    public void Flag_ZeroBlockDays_BlocksUntilRemoved()
    {
        // Arrange
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero));
        var list = NewList(clock, scanners: new ScannerOptions { BlockDays = 0 });
        var caller = Context("203.0.113.70", local: false);

        // Act
        list.Flag(caller, "trap");
        clock.Advance(TimeSpan.FromDays(3000));
        var blockedLater = list.IsBlocked(caller);
        var id = list.List().Single().Id;
        list.Clear(id);

        // Assert
        blockedLater.Should().BeTrue();
        list.IsBlocked(caller).Should().BeFalse();
    }

    /// <summary>Verifies that a long block (beyond the days the daily key reaches back) still holds, and ends on time.</summary>
    [Fact]
    public void Flag_LongBlock_HoldsUntilItsEnd()
    {
        // Arrange
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero));
        var list = NewList(clock, scanners: new ScannerOptions { BlockDays = 100 });
        var caller = Context("203.0.113.71", local: false);
        list.Flag(caller, "trap");

        // Act
        clock.Advance(TimeSpan.FromDays(99));
        var during = list.IsBlocked(caller);
        clock.Advance(TimeSpan.FromDays(2));
        var after = list.IsBlocked(caller);

        // Assert
        during.Should().BeTrue();
        after.Should().BeFalse();
    }

    /// <summary>Verifies that with the switch off nobody is blocked and a probe only gets the plain 404.</summary>
    [Fact]
    public async Task Get_ProbePathWithTheSwitchOff_BlocksNobody()
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback, NoTarpit, "--Stratos:Security:Scanners:Enabled=false");
        await using var running = await host.StartAsync(cancellationToken: Ct);
        using var caller = Outside(running, "203.0.113.72");

        // Act
        using var probe = await caller.GetAsync("/.env", Ct);
        using var next = await caller.GetAsync(Public, Ct);

        // Assert
        probe.StatusCode.Should().Be(HttpStatusCode.NotFound);
        next.StatusCode.Should().Be(HttpStatusCode.OK);
        running.App.Services.GetRequiredService<ScannerBlockList>().List().Should().BeEmpty();
    }

    /// <summary>Verifies that a server admin reads and changes the switch and the duration, and that a duration beyond 9999 days is refused.</summary>
    [Fact]
    public async Task Admin_ScannerSettings_ReadChangeAndRefuseTooLong()
    {
        // Arrange
        using var host = TestHost.Create(NoTarpit);
        await using var running = await host.StartAsync(cancellationToken: Ct);
        await running.SignInAsAdminAsync(Ct);

        // Act
        var before = await running.Client.GetFromJsonAsync<ScannerSettingsDto>("/api/v1/system/scanner-settings", StratosJson.Options, Ct);
        using var changed = await running.Client.PutAsJsonAsync("/api/v1/system/scanner-settings", new SetScannerSettingsRequest(false, 9999), StratosJson.Options, Ct);
        using var tooLong = await running.Client.PutAsJsonAsync("/api/v1/system/scanner-settings", new SetScannerSettingsRequest(true, 10000), StratosJson.Options, Ct);
        var after = await running.Client.GetFromJsonAsync<ScannerSettingsDto>("/api/v1/system/scanner-settings", StratosJson.Options, Ct);

        // Assert
        before.Should().Be(new ScannerSettingsDto(true, 3));
        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        tooLong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        after.Should().Be(new ScannerSettingsDto(false, 9999));
    }

    /// <summary>Verifies that a settings change with a field missing answers 400 and changes nothing, so an empty body cannot switch the traps off.</summary>
    [Theory]
    [InlineData("{}")]
    [InlineData("{\"enabled\":false}")]
    [InlineData("{\"blockDays\":9999}")]
    public async Task Admin_ScannerSettingsWithAFieldMissing_IsRefusedAndChangesNothing(string body)
    {
        // Arrange
        using var host = TestHost.Create(NoTarpit);
        await using var running = await host.StartAsync(cancellationToken: Ct);
        await running.SignInAsAdminAsync(Ct);

        // Act
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var refused = await running.Client.PutAsync("/api/v1/system/scanner-settings", content, Ct);
        var after = await running.Client.GetFromJsonAsync<ScannerSettingsDto>("/api/v1/system/scanner-settings", StratosJson.Options, Ct);

        // Assert
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        after.Should().Be(new ScannerSettingsDto(true, 3));
    }

    /// <summary>Verifies that the audit entry of a settings change records the new values, not only the key (SEC-08 S3).</summary>
    [Fact]
    public async Task Admin_ScannerSettingsChange_AuditRecordsTheNewValues()
    {
        // Arrange
        using var host = TestHost.Create(NoTarpit);
        await using var running = await host.StartAsync(cancellationToken: Ct);
        await running.SignInAsAdminAsync(Ct);

        // Act
        using var changed = await running.Client.PutAsJsonAsync("/api/v1/system/scanner-settings", new SetScannerSettingsRequest(false, 9999), StratosJson.Options, Ct);
        var entries = await running.App.Services.GetRequiredService<IAuditStore>().ReadPageAsync(0, 1000, Ct);
        var details = entries.Select(entry => entry.Draft).Where(draft => draft.EventType == AuditEventTypes.SettingChanged).Select(draft => draft.DetailsJson).ToArray();

        // Assert
        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        details.Should().ContainSingle().Which.Should().Be("{\"key\":\"security.scanners.enabled\",\"enabled\":false,\"blockDays\":9999}");
    }

    /// <summary>Verifies that the scanner settings are for server admins only.</summary>
    [Fact]
    public async Task Get_ScannerSettingsWithoutSignIn_IsRefused()
    {
        // Arrange
        using var host = TestHost.Create(NoTarpit);
        await using var running = await host.StartAsync(cancellationToken: Ct);

        // Act
        using var response = await running.Client.GetAsync("/api/v1/system/scanner-settings", Ct);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies the options: 9999 days is the longest block and 10000 stops the start-up.</summary>
    /// <param name="days">The configured days.</param>
    /// <param name="fails">Whether the start-up check fails.</param>
    [Theory]
    [InlineData(0, false)]
    [InlineData(9999, false)]
    [InlineData(10000, true)]
    [InlineData(-1, true)]
    public void Validate_BlockDays_AcceptsZeroToNineThousandNineHundredNinetyNine(int days, bool fails)
    {
        var result = new ScannerOptionsValidator().Validate(null, new ScannerOptions { BlockDays = days });

        result.Failed.Should().Be(fails);
    }

    /// <summary>Verifies SEC-08.3: a caller who is not a server admin gets no list.</summary>
    [Fact]
    public async Task Get_BlocksWithoutSignIn_IsRefused()
    {
        // Arrange
        using var host = TestHost.Create(NoTarpit);
        await using var running = await host.StartAsync(cancellationToken: Ct);

        // Act
        using var response = await running.Client.GetAsync("/api/v1/system/blocks", Ct);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies the options: an empty probe path would trap every request and stops the start-up.</summary>
    [Fact]
    public void Validate_EmptyProbePath_Fails()
    {
        // Arrange
        var options = new ScannerOptions { ProbePaths = ["/ok", "/"] };

        // Act
        var result = new ScannerOptionsValidator().Validate(null, options);

        // Assert
        result.Failed.Should().BeTrue();
    }

    /// <summary>Verifies the review's B2: a reverse proxy on the home network that is not listed as trusted is never blocked, whatever it forwards.</summary>
    [Fact]
    public async Task Get_ProbePathThroughAnUntrustedLanProxy_BlocksNobody()
    {
        // Arrange
        using var host = TestHost.Create(NoTarpit);
        await using var running = await host.StartAsync(cancellationToken: Ct);
        using var viaProxy = Outside(running, "203.0.113.70");

        // Act
        using var probe = await viaProxy.GetAsync("/.env", Ct);
        using var after = await viaProxy.GetAsync(Public, Ct);

        // Assert
        probe.StatusCode.Should().Be(HttpStatusCode.NotFound);
        after.StatusCode.Should().NotBe(HttpStatusCode.NotFound);
        running.App.Services.GetRequiredService<ScannerBlockList>().List().Should().BeEmpty();
    }

    /// <summary>Verifies the review's H1: one IPv6 /64 is one caller, and the list never grows past its cap.</summary>
    [Fact]
    public void Flag_ManyAddressesOfOneIpv6Prefix_MakeOneBlockAndTheListIsCapped()
    {
        // Arrange
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero));
        var list = NewList(clock);

        // Act
        for (var i = 0; i < 10_000; i++)
        {
            list.Flag(Context($"2001:db8:1:2:{i:x}:0:0:1", local: false), "trap");
        }

        var oneCaller = list.List().Count;
        for (var i = 0; i < ScannerBlockList.MaxBlocks + 100; i++)
        {
            list.Flag(Context($"{20 + (i >> 16)}.{(i >> 8) & 255}.{i & 255}.9", local: false), "trap");
        }

        // Assert
        oneCaller.Should().Be(1);
        list.List().Count.Should().BeLessThanOrEqualTo(ScannerBlockList.MaxBlocks);
    }

    /// <summary>Verifies the review's N1: a full list drops its oldest tenth in one go, so the sort does not run for every new block.</summary>
    [Fact]
    public void Flag_FullList_DropsTheOldestTenthAtOnce()
    {
        // Arrange
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero));
        var list = NewList(clock);
        for (var i = 0; i < ScannerBlockList.MaxBlocks; i++)
        {
            list.Flag(Context($"{20 + (i >> 16)}.{(i >> 8) & 255}.{i & 255}.9", local: false), "trap");
            clock.Advance(TimeSpan.FromMilliseconds(1));
        }

        var oldest = Context("20.0.0.9", local: false);
        var newest = Context($"{20 + ((ScannerBlockList.MaxBlocks - 1) >> 16)}.{((ScannerBlockList.MaxBlocks - 1) >> 8) & 255}.{(ScannerBlockList.MaxBlocks - 1) & 255}.9", local: false);

        // Act
        list.Flag(Context("198.51.100.1", local: false), "trap");

        // Assert
        list.List().Count.Should().Be(ScannerBlockList.MaxBlocks - (ScannerBlockList.MaxBlocks / 10) + 1);
        list.IsBlocked(oldest).Should().BeFalse();
        list.IsBlocked(newest).Should().BeTrue();
    }

    /// <summary>Verifies the review's L1: only the full identifier clears a block, not a prefix of it.</summary>
    [Fact]
    public void Clear_PrefixOfAnId_ClearsNothing()
    {
        // Arrange
        var list = NewList(new ManualTimeProvider(DateTimeOffset.UnixEpoch));
        var caller = Context("203.0.113.5", local: false);
        list.Flag(caller, "trap");
        var id = list.List()[0].Id;

        // Act
        var byPrefix = list.Clear(id[..1]);
        var exact = list.Clear(id);

        // Assert
        byPrefix.Should().BeFalse();
        exact.Should().BeTrue();
        list.IsBlocked(caller).Should().BeFalse();
    }

    /// <summary>Verifies the review's H2: a 429 of the device-poll policy (a TV waiting for its sign-in) does not block the caller.</summary>
    [Fact]
    public async Task Get_DevicePollRateLimited_DoesNotBlock()
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback, NoTarpit, "--Stratos:Security:DevicePollPermitPerMinute=1");
        await using var running = await host.StartAsync(app => app.MapGet("/poll-test", () => Results.Ok()).RequireRateLimiting(RateLimitPolicies.DevicePoll), Ct);
        using var tv = Outside(running, "203.0.113.80");

        // Act
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            using var response = await tv.GetAsync("/poll-test", Ct);
            statuses.Add(response.StatusCode);
        }

        using var after = await tv.GetAsync(Public, Ct);

        // Assert
        statuses.Should().Contain(HttpStatusCode.TooManyRequests);
        after.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies the review's M3: a probe path that covers a real route is not used, so it cannot trap the server's own clients.</summary>
    [Fact]
    public async Task Get_ProbePathCoveringARoute_IsDropped()
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback, NoTarpit, "--Stratos:Security:Scanners:ProbePaths:0=/api");
        await using var running = await host.StartAsync(cancellationToken: Ct);
        using var caller = Outside(running, "203.0.113.90");

        // Act
        using var first = await caller.GetAsync(Public, Ct);
        using var second = await caller.GetAsync(Public, Ct);

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies the review's M1: the 404 of an unknown path, of a trap, of a block and of the administration gate carry the same headers.</summary>
    [Fact]
    public async Task Get_NotFoundFromEveryPlace_LooksTheSame()
    {
        // Arrange
        using var host = TestHost.Create(TrustLoopback, NoTarpit);
        await using var running = await host.StartAsync(cancellationToken: Ct);
        using var plain = Outside(running, "203.0.113.101");
        using var trapped = Outside(running, "203.0.113.102");
        using var gate = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{running.App.Services.GetRequiredService<IOptions<Stratos.MediaServer.AdminListener.AdminListenerOptions>>().Value.HttpPort}") };
        gate.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.103");

        // Act
        using var unknown = await plain.GetAsync("/no-such-page", Ct);
        using var trap = await trapped.GetAsync("/.env", Ct);
        using var blocked = await trapped.GetAsync("/no-such-page", Ct);
        using var admin = await gate.GetAsync("/api/v1/system/blocks", Ct);

        // Assert
        var expected = Shape(unknown);
        foreach (var response in new[] { trap, blocked, admin })
        {
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            Shape(response).Should().Equal(expected);
        }

        static string[] Shape(HttpResponseMessage response) =>
        [
            .. response.Headers.Concat(response.Content.Headers)
                .Select(header => header.Key)
                .Where(name => name is not ("Date" or "Transfer-Encoding" or "Content-Length"))
                .Order(StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>
    /// Verifies SEC-08: status, headers and body of an unknown route, a setup route after setup, and an admin
    /// route on the public port are byte for byte identical.
    /// </summary>
    [Fact]
    public async Task Get_UnknownRoute_SetupAfterSetup_AndAdminOnPublicPort_AreByteForByteIdentical()
    {
        // Arrange
        using var host = TestHost.Create(NoTarpit);
        await using var running = await host.StartAsync(cancellationToken: Ct);
        await StratosHost.MigrateAsync(running.App, Ct);

        // Perform setup so setup routes transition to 404
        var setupRequest = new SetupAdminRequest(
            AdminSignIn.Email, AdminSignIn.Password, "Admin", "UTC",
            TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "en", "en");
        using var setupDone = await running.Client.PostAsJsonAsync("/api/v1/setup/admin", setupRequest, StratosJson.Options, Ct);
        setupDone.StatusCode.Should().Be(HttpStatusCode.Created);

        // Act: test on the public media port without AdminPortRoutingHandler
        using var publicPort = new HttpClient { BaseAddress = running.Client.BaseAddress };
        using var unknown = await publicPort.GetAsync("/api/v1/no-such-route", Ct);
        using var setupAfter = await publicPort.GetAsync("/api/v1/setup/status", Ct);
        using var adminOnPublic = await publicPort.GetAsync("/api/v1/system/admin-path", Ct);

        // Assert: status code
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        setupAfter.StatusCode.Should().Be(HttpStatusCode.NotFound);
        adminOnPublic.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Assert: body byte for byte identical
        var unknownBytes = await unknown.Content.ReadAsByteArrayAsync(Ct);
        var setupBytes = await setupAfter.Content.ReadAsByteArrayAsync(Ct);
        var adminBytes = await adminOnPublic.Content.ReadAsByteArrayAsync(Ct);

        unknownBytes.Should().Equal(Encoding.UTF8.GetBytes("Not Found"));
        setupBytes.Should().Equal(unknownBytes);
        adminBytes.Should().Equal(unknownBytes);

        // Assert: headers
        HeaderMap(setupAfter).Should().Equal(HeaderMap(unknown));
        HeaderMap(adminOnPublic).Should().Equal(HeaderMap(unknown));

        static Dictionary<string, string> HeaderMap(HttpResponseMessage response) =>
            response.Headers.Concat(response.Content.Headers)
                .Where(h => h.Key is not "Date")
                .ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
    }

    private static HttpClient Outside(RunningHost running, string address)
    {
        var client = running.NewClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", address);
        return client;
    }

    private static ScannerBlockList NewList(TimeProvider clock, string[]? trusted = null, ScannerOptions? scanners = null)
    {
        var options = Options.Create(scanners ?? new ScannerOptions());
        var store = Substitute.For<IServerSettingStore>();
        store.GetAsync(default!, default).ReturnsForAnyArgs(Task.FromResult<ServerSetting?>(null));
        return new(options, new ScannerSettings(options, store, clock, new MigrationState()), Options.Create(new NetworkOptions { TrustedProxies = trusted ?? [] }), clock, NullLogger<ScannerBlockList>.Instance);
    }

    // A request whose connection comes from the given address (null: unknown), straight, with no proxy in between.
    private static DefaultHttpContext Context(string? address, bool local)
    {
        _ = local;
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = address is null ? null : IPAddress.Parse(address);
        return context;
    }
}
