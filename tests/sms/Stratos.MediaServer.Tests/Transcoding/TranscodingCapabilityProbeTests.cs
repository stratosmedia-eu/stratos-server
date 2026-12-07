// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Ffmpeg;
using Stratos.MediaServer.Health;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Ffmpeg;
using Stratos.MediaEngine.Running;
using Stratos.MediaServer.Transcoding;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Jobs;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Stratos.MediaServer.Tests.Transcoding;

/// <summary>Verifies the in-memory FFmpeg codec matrix with a fake process runner.</summary>
public sealed class TranscodingCapabilityProbeTests
{
    /// <summary>Verifies hardware codecs are reported only when their one-second test runs succeed.</summary>
    [Fact]
    public async Task ProbeAsync_UsesFakeFfmpegAndKeepsOnlySuccessfulEncodes()
    {
        // Arrange
        var provider = new FakeFfmpegProvider(new FfmpegDiscovery(FfmpegStatus.Available, "available", new FfmpegToolchain(
            "/ffmpeg", "/ffprobe", "test", "test-version",
            new FfmpegCapabilities(
                new HashSet<string>(["libx264", "libx265", "libsvtav1", "h264_vaapi", "hevc_vaapi", "av1_vaapi"], StringComparer.Ordinal),
                new HashSet<string>(["h264", "hevc", "av1"], StringComparer.Ordinal),
                ["vaapi"]))));
        var runner = new FakeFfmpegRunner(command => command.Arguments.Contains("hevc_vaapi", StringComparer.Ordinal));
        using var logs = new CollectingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(logs));
        var probe = new TranscodingCapabilityProbe(provider, runner, TimeProvider.System, loggerFactory.CreateLogger<TranscodingCapabilityProbe>());

        // Act
        await probe.ProbeAsync(TestContext.Current.CancellationToken);

        // Assert
        var result = probe.Get();
        result.FfmpegPath.Should().Be("/ffmpeg");
        result.FfmpegVersion.Should().Be("test-version");
        result.ProbedAt.Should().NotBeNull();
        result.Backends.Select(backend => backend.Name).Should().Equal("software", "vaapi");
        result.Backends[0].Encode.Should().Equal("h264", "hevc", "hevc10", "av1");
        result.Backends[1].Encode.Should().Equal("h264", "av1");
        result.Backends[1].Decode.Should().Equal("h264", "hevc", "hevc10", "av1");
        runner.Commands.Should().Contain(command => command.Arguments.Contains("-hwaccel", StringComparer.Ordinal));
        runner.Commands.Should().Contain(command => command.Arguments.Contains("-profile:v", StringComparer.Ordinal) && command.Arguments.Contains("main10", StringComparer.Ordinal));
        var failedHardwareProbeIndex = runner.Commands.FindIndex(command => command.Arguments.Contains("hevc_vaapi", StringComparer.Ordinal));
        runner.Options[failedHardwareProbeIndex]!.FailureLogLevel.Should().Be(LogLevel.Debug);
        logs.Entries.Where(entry => entry.Level == LogLevel.Information).Select(entry => entry.Message).Should().ContainSingle("Transcoding backends found: software, vaapi.");
    }

    /// <summary>Verifies a missing FFmpeg leaves a timestamped software-only matrix and starts no probe process.</summary>
    [Fact]
    public async Task ProbeAsync_FfmpegMissing_ReturnsSoftwareOnlyMatrix()
    {
        // Arrange
        var provider = new FakeFfmpegProvider(new FfmpegDiscovery(FfmpegStatus.NotFound, "missing", null));
        var runner = new FakeFfmpegRunner();
        var probe = new TranscodingCapabilityProbe(provider, runner, TimeProvider.System, NullLogger<TranscodingCapabilityProbe>.Instance);

        // Act
        await probe.ProbeAsync(TestContext.Current.CancellationToken);

        // Assert
        var result = probe.Get();
        result.FfmpegPath.Should().BeNull();
        result.FfmpegVersion.Should().BeNull();
        result.ProbedAt.Should().NotBeNull();
        result.Backends.Select(backend => backend.Name).Should().Equal("software");
        runner.Commands.Should().BeEmpty();
    }

    /// <summary>Verifies the probe command lines on a machine with a render node: the QSV encode derives from VA-API and uploads with extra frames, decodes open the device by name.</summary>
    [Fact]
    public async Task ProbeAsync_WithRenderNode_OpensTheDeviceAndGivesQsvExtraFrames()
    {
        // Arrange
        var provider = new FakeFfmpegProvider(new FfmpegDiscovery(FfmpegStatus.Available, "available", new FfmpegToolchain(
            "/ffmpeg", "/ffprobe", "test", "test-version",
            new FfmpegCapabilities(
                new HashSet<string>(["libx264", "h264_vaapi", "h264_qsv"], StringComparer.Ordinal),
                new HashSet<string>(["h264", "h264_qsv"], StringComparer.Ordinal),
                ["vaapi", "qsv"]))));
        var runner = new FakeFfmpegRunner(_ => false);
        var probe = new TranscodingCapabilityProbe(provider, runner, TimeProvider.System, NullLogger<TranscodingCapabilityProbe>.Instance, () => "/dev/dri/renderD128");

        // Act
        await probe.ProbeAsync(TestContext.Current.CancellationToken);

        // Assert
        var qsvEncode = runner.Commands.Single(command => command.Arguments.Contains("h264_qsv", StringComparer.Ordinal) && command.Arguments.Contains("-filter_hw_device", StringComparer.Ordinal));
        qsvEncode.Arguments.Should().Contain("vaapi=va:/dev/dri/renderD128").And.Contain("qsv=hw@va");
        qsvEncode.Arguments.Should().Contain(argument => argument.Contains("hwupload=extra_hw_frames=", StringComparison.Ordinal) && argument.Contains("64", StringComparison.Ordinal));
        var vaapiEncode = runner.Commands.Single(command => command.Arguments.Contains("h264_vaapi", StringComparer.Ordinal));
        vaapiEncode.Arguments.Should().Contain("vaapi=hw:/dev/dri/renderD128");
        runner.Commands.Should().Contain(command => command.Arguments.Contains("-hwaccel_device", StringComparer.Ordinal) && command.Arguments.Contains("vaapi", StringComparer.Ordinal));
        runner.Commands.Should().Contain(command => command.Arguments.Contains("h264_qsv", StringComparer.Ordinal) && command.Arguments.Contains("-c:v", StringComparer.Ordinal) && !command.Arguments.Contains("-hwaccel", StringComparer.Ordinal));
        probe.Get().Backends.Select(backend => backend.Name).Should().Equal("software", "vaapi", "qsv");
    }

    /// <summary>Verifies the startup scheduler queues the probe after migrations are complete.</summary>
    [Fact]
    public async Task Scheduler_StartAfterMigrations_QueuesHighPriorityProbe()
    {
        // Arrange
        var migrations = new MigrationState();
        migrations.MarkCompleted();
        var queue = new FakeBackgroundJobQueue();
        var scheduler = new TranscodingProbeScheduler(queue, migrations, TimeProvider.System, new ProductionEnvironment(), NullLogger<TranscodingProbeScheduler>.Instance);

        // Act
        await scheduler.StartAsync(TestContext.Current.CancellationToken);
        await queue.Enqueued.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await scheduler.StopAsync(TestContext.Current.CancellationToken);

        // Assert
        queue.Request.Should().NotBeNull();
        queue.Request!.Kind.Should().Be(TranscodingProbeJobHandler.JobKind);
        queue.Request.Priority.Should().Be(BackgroundJobPriority.High);
    }

    private sealed class FakeFfmpegProvider(FfmpegDiscovery discovery) : IFfmpegProvider
    {
        public Task<FfmpegDiscovery> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(discovery);
    }

    private sealed class FakeFfmpegRunner(Func<FfmpegCommand, bool>? fail = null) : IFfmpegRunner
    {
        public List<FfmpegCommand> Commands { get; } = [];

        public List<FfmpegRunOptions?> Options { get; } = [];

        public Task<Stratos.Core.Results.Result<FfmpegOutput>> RunAsync(FfmpegCommand command, FfmpegRunOptions? options = null, CancellationToken cancellationToken = default)
        {
            Commands.Add(command);
            Options.Add(options);
            if (fail?.Invoke(command) == true)
            {
                return Task.FromResult<Stratos.Core.Results.Result<FfmpegOutput>>(FfmpegErrors.Failed(1));
            }

            if (command.Arguments.Contains("matroska", StringComparer.Ordinal) && command.Arguments.LastOrDefault(argument => argument.StartsWith("file:", StringComparison.Ordinal)) is { } output)
            {
                File.WriteAllBytes(output["file:".Length..], [0x01]);
            }

            return Task.FromResult<Stratos.Core.Results.Result<FfmpegOutput>>(new FfmpegOutput(string.Empty, false, string.Empty));
        }
    }

    private sealed class FakeBackgroundJobQueue : IBackgroundJobQueue
    {
        public TaskCompletionSource<BackgroundJobRequest> Enqueued { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public BackgroundJobRequest? Request { get; private set; }

        public Task<Guid> EnqueueAsync(BackgroundJobRequest request, CancellationToken cancellationToken = default)
        {
            Request = request;
            Enqueued.TrySetResult(request);
            return Task.FromResult(Guid.CreateVersion7());
        }
    }

    private sealed class ProductionEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;

        public string ApplicationName { get; set; } = "Stratos.Tests";

        public string ContentRootPath { get; set; } = Path.GetTempPath();

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
