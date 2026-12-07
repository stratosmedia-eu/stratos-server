// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Ffmpeg;
using Stratos.MediaEngine.Running;

namespace Stratos.MediaEngine.Tests.Running;

/// <summary>Tests for the <c>sme</c> switch, its fallback, its report, and the routing of calls through it (ENG-SME-01).</summary>
public sealed class SmeFrontDoorTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("stratos-sme-").FullName;

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies the report summary: all lines served is served; one handed-on line makes it a fallback with its reason; junk lines are ignored; no mode line is no report.</summary>
    [Fact]
    public void Parse_ReportLines_SummarizesServedAndFallback()
    {
        // Arrange
        const string served = "{\"time\":\"t\",\"mode\":\"served\",\"family\":\"remux\",\"args_hash\":\"a\"}\n{\"mode\":\"served\",\"family\":\"remux\"}\n";
        const string fallback = "{\"mode\":\"fallback\",\"family\":\"filter\",\"reason\":\"unsupported filter\"}\nnot json\n{\"mode\":\"serv";

        // Act
        var first = SmeReport.Parse(served);
        var second = SmeReport.Parse(fallback);
        var none = SmeReport.Parse("nothing useful\n{\"x\":1}\n");

        // Assert
        first.Should().Be(new SmeReport(true, "remux", null));
        second.Should().Be(new SmeReport(false, "filter", "unsupported filter"));
        none.Should().BeNull();
    }

    /// <summary>Verifies that the default engine and an unknown value leave <c>sme</c> off, and that an unknown value warns once.</summary>
    [Theory]
    [InlineData("ffmpeg", 0)]
    [InlineData("", 0)]
    [InlineData("smee", 1)]
    public async Task GetAsync_NotSme_ReturnsNull(string engine, int warnings)
    {
        // Arrange
        var log = new ListLogger<SmeSelector>();
        var selector = Selector(engine, null, new FakeTools(0, "sme 1.0"), log, [], _ => null);

        // Act
        var first = await selector.GetAsync(Cancel);
        var second = await selector.GetAsync(Cancel);

        // Assert
        first.Should().BeNull();
        second.Should().BeNull();
        log.Warnings.Should().Be(warnings);
    }

    /// <summary>Verifies that a found <c>sme</c> that answers <c>--version</c> is used, the first line is its version, and the decision is made once.</summary>
    [Fact]
    public async Task GetAsync_SmeFoundAndAnswers_ReturnsItWithItsVersion()
    {
        // Arrange
        var tools = new FakeTools(0, "sme 0.3.1 (abc)\nmore");
        var selector = Selector("SME", "/opt/sme/sme", tools, new ListLogger<SmeSelector>(), ["/opt/sme/sme"], _ => null);

        // Act
        var engine = await selector.GetAsync(Cancel);
        await selector.GetAsync(Cancel);

        // Assert
        engine.Should().Be(new SmeEngine("/opt/sme/sme", "sme 0.3.1 (abc)"));
        tools.Calls.Should().Equal("/opt/sme/sme --version");
    }

    /// <summary>Verifies the fallback: a missing <c>sme</c>, one that fails <c>--version</c>, and an explicit path that is wrong (even with a good copy on the PATH) all give FFmpeg directly with one warning.</summary>
    [Theory]
    [InlineData("missing")]
    [InlineData("fails")]
    [InlineData("wrong explicit path")]
    public async Task GetAsync_SmeUnusable_FallsBackWithOneWarning(string case_)
    {
        // Arrange
        var log = new ListLogger<SmeSelector>();
        var good = Path.Combine("bin", "sme");
        var selector = case_ switch
        {
            "missing" => Selector("sme", null, new FakeTools(0, "x"), log, [], _ => null),
            "fails" => Selector("sme", null, new FakeTools(2, string.Empty), log, [good], name => name == "PATH" ? "bin" : null),
            _ => Selector("sme", "/nope/sme", new FakeTools(0, "x"), log, [good], name => name == "PATH" ? "bin" : null),
        };

        // Act
        var engine = await selector.GetAsync(Cancel);
        await selector.GetAsync(Cancel);

        // Assert
        engine.Should().BeNull();
        log.Warnings.Should().Be(1);
    }

    /// <summary>Verifies the routing with the real FFmpeg standing in for <c>sme</c> (as the card says): a remux goes through it and succeeds, a missing report is only noted, and the report file is gone afterwards.</summary>
    [Fact]
    public async Task RunAsync_SmePointsAtPlainFfmpeg_RemuxesAsBefore()
    {
        // Arrange
        var discovery = await RealFfmpeg.RequireAsync();
        var log = new ListLogger<FfmpegRunner>();
        var runner = Runner(discovery, discovery.Toolchain!.FfmpegPath, log);
        var output = Path.Combine(_directory, "out.mkv");

        // Act
        var result = await runner.RunAsync(Clip(MediaOutput.ToFile(output)), cancellationToken: Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        new FileInfo(output).Length.Should().BeGreaterThan(0);
        log.Messages.Should().Contain(message => message.Contains("sme (no report)", StringComparison.Ordinal));
        Directory.GetFiles(Path.GetTempPath(), "stratos-sme-*.jsonl").Should().BeEmpty();
    }

    /// <summary>Verifies with a stand-in <c>sme</c> script: it gets the FFmpeg arguments unchanged, <c>probe</c> in front of ffprobe's, the paths of the real tools and a report file in its environment, and its report ends up in the log.</summary>
    [Fact]
    public async Task RunAsync_FakeSme_GetsTheCommandLineEnvironmentAndReportsItsMode()
    {
        // Arrange
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in sme is a shell script.");
        var discovery = await RealFfmpeg.RequireAsync();
        var record = Path.Combine(_directory, "record.txt");
        var script = Path.Combine(_directory, "sme");
        await File.WriteAllTextAsync(
            script,
            "#!/bin/sh\n[ \"$1\" = \"--version\" ] && { echo 'sme 9.9.9-test'; exit 0; }\n"
            + $"echo \"$@\" >> '{record}'\necho \"$SME_FFMPEG_PATH|$SME_FFPROBE_PATH\" >> '{record}'\n"
            + "echo '{\"mode\":\"fallback\",\"family\":\"filter\",\"reason\":\"test reason\"}' > \"$SME_REPORT\"\n"
            + "case \"$1\" in probe) shift; exec \"$SME_FFPROBE_PATH\" \"$@\";; *) exec \"$SME_FFMPEG_PATH\" \"$@\";; esac\n",
            Cancel);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var log = new ListLogger<FfmpegRunner>();
        var runner = Runner(discovery, script, log);
        var output = Path.Combine(_directory, "out.mkv");

        // Act
        var written = await runner.RunAsync(Clip(MediaOutput.ToFile(output)), cancellationToken: Cancel);
        var probed = await runner.RunAsync(new FfprobeCommandBuilder(MediaInput.FromFile(output)).ShowFormat().Build(), cancellationToken: Cancel);

        // Assert
        written.IsSuccess.Should().BeTrue(written.IsFailure ? written.Error.ToString() : string.Empty);
        probed.IsSuccess.Should().BeTrue(probed.IsFailure ? probed.Error.ToString() : string.Empty);
        var lines = await File.ReadAllLinesAsync(record, Cancel);
        lines[0].Should().Contain("-f matroska", "sme gets exactly the arguments FFmpeg would get");
        lines[1].Should().Be($"{discovery.Toolchain!.FfmpegPath}|{discovery.Toolchain.FfprobePath}");
        lines[2].Should().StartWith("probe ", "ffprobe's command line goes behind 'sme probe'");
        log.Messages.Should().Contain(message => message.Contains("sme handed to FFmpeg (filter: test reason)", StringComparison.Ordinal) && message.Contains("9.9.9-test", StringComparison.Ordinal));
    }

    /// <summary>
    /// Verifies the last line of sme's report is logged before the file is deleted, cut before its first <c>/</c> or <c>=</c>, so the
    /// path and value after it never reach the log.
    /// </summary>
    [Fact]
    public async Task RunAsync_ReportWithAPathInItsLastLine_LogsTheReportLine()
    {
        // Arrange
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in sme is a shell script.");
        var discovery = await RealFfmpeg.RequireAsync();
        var script = Path.Combine(_directory, "sme");
        await File.WriteAllTextAsync(
            script,
            "#!/bin/sh\n[ \"$1\" = \"--version\" ] && { echo 'sme 9.9.9-test'; exit 0; }\n"
            + "printf '%s\\n' '{\"mode\":\"served\",\"family\":\"remux\"}' '{\"mode\":\"fallback\",\"family\":\"filter\",\"option\":\"preset=/tmp/secret\"}' > \"$SME_REPORT\"\nexit 0\n",
            Cancel);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var log = new ListLogger<FfmpegRunner>();
        var runner = Runner(discovery, script, log);

        // Act
        var result = await runner.RunAsync(Clip(MediaOutput.ToFile(Path.Combine(_directory, "out.mkv"))), cancellationToken: Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        log.Messages.Should().ContainSingle(message => message.Contains("sme report line:", StringComparison.Ordinal))
            .Which.Should().Contain("{\"mode\":\"fallback\",\"family\":\"filter\",\"option\":\"preset");
        log.Messages.Should().NotContain(message => message.Contains("/tmp/secret", StringComparison.Ordinal) || message.Contains("preset=", StringComparison.Ordinal));
    }

    /// <summary>Verifies a run its caller stops still logs the outcome sme wrote, marked as stopped.</summary>
    [Fact]
    public async Task RunAsync_CancelledWhileRunning_LogsTheReportedOutcomeAsStopped()
    {
        // Arrange
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in sme is a shell script.");
        var discovery = await RealFfmpeg.RequireAsync();
        var script = Path.Combine(_directory, "sme");
        await File.WriteAllTextAsync(
            script,
            "#!/bin/sh\n[ \"$1\" = \"--version\" ] && { echo 'sme 9.9.9-test'; exit 0; }\n"
            + "echo '{\"mode\":\"served\",\"family\":\"remux\"}' > \"$SME_REPORT\"\nexec sleep 30\n",
            Cancel);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var log = new ListLogger<FfmpegRunner>();
        var runner = Runner(discovery, script, log);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        // Act
        var run = () => runner.RunAsync(Clip(MediaOutput.ToFile(Path.Combine(_directory, "stopped.mkv"))), cancellationToken: stop.Token);

        // Assert
        await run.Should().ThrowAsync<OperationCanceledException>();
        log.Messages.Should().Contain(message => message.Contains("sme served (remux) (stopped)", StringComparison.Ordinal) && message.Contains("9.9.9-test", StringComparison.Ordinal));
    }

    private static FfmpegCommand Clip(MediaOutput output) => new FfmpegCommandBuilder(FfmpegJobKind.Probe)
        .GeneratedInput(FilterGraph.Of(new Filter("color").With("size", "16x16").With("duration", 0.04)))
        .Output(output, options => options.VideoFrames(1).Format("matroska"))
        .Build();

    private static SmeSelector Selector(string engine, string? smePath, IToolRunner tools, ILogger<SmeSelector> log, string[] existing, Func<string, string?> environment) =>
        new(Options.Create(new MediaEngineOptions { Engine = engine, SmePath = smePath }), tools, log, environment, existing.Contains, "/app");

    private static FfmpegRunner Runner(FfmpegDiscovery discovery, string smePath, ILogger<FfmpegRunner> log)
    {
        var options = Options.Create(new FfmpegRunnerOptions());
        var selector = new SmeSelector(
            Options.Create(new MediaEngineOptions { Engine = "sme", SmePath = smePath }),
            new ProcessToolRunner(),
            new ListLogger<SmeSelector>(),
            _ => null,
            File.Exists,
            "/app");
        return new FfmpegRunner(new FixedFfmpegProvider(discovery), new FfmpegLimiter(options), options, log, selector);
    }

    private sealed class FakeTools(int exitCode, string output) : IToolRunner
    {
        public List<string> Calls { get; } = [];

        public Task<ToolOutput?> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
        {
            Calls.Add($"{executable} {string.Join(' ', arguments)}");
            return Task.FromResult<ToolOutput?>(new ToolOutput(exitCode, output));
        }
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];

        public int Warnings { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
            if (logLevel == LogLevel.Warning)
            {
                Warnings++;
            }
        }
    }
}
