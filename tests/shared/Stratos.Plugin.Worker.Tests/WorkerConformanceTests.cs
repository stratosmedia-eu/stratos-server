// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Bogus;
using Grpc.Core;
using Stratos.Plugin.Protocol;
using Stratos.Plugin.Protocol.Conformance;
using Stratos.Plugin.Protocol.V1;
using Stratos.Sdk;
using AbstractionsMetadataStatus = Stratos.Plugin.Abstractions.Metadata.MetadataStatus;
using ItemIdentityContract = Stratos.Plugin.Abstractions.Scanning.ItemIdentity;
using MetadataRequestContract = Stratos.Plugin.Abstractions.Metadata.MetadataRequest;

namespace Stratos.Plugin.Worker.Tests;

/// <summary>Runs the shared worker protocol conformance suite against the .NET SDK and checks its metadata boundary.</summary>
public sealed class WorkerConformanceTests : WorkerConformanceContract
{
    private readonly Faker _faker = new();

    /// <inheritdoc/>
    protected override WorkerLaunch? Launch => new("dotnet", [Path.Combine(AppContext.BaseDirectory, "worker-sample", "Stratos.Plugin.Worker.TestHost.dll")]);

    /// <summary>Verifies that the kind filter returns not found for a kind the provider did not advertise.</summary>
    [Fact]
    public async Task GetMetadataAsync_UnadvertisedKind_ReturnsNotFound()
    {
        // Arrange
        await using var worker = await StartAsync();
        var metadata = new MetadataProvider.MetadataProviderClient(worker.Channel);
        await HandshakeAsync(worker);
        var request = Request(ItemKind.Episode, _faker.Commerce.ProductName());

        // Act
        var result = await metadata.GetMetadataAsync(request, worker.Call(Cancel));

        // Assert
        MetadataMessages.FromMessage(result).Status.Should().Be(AbstractionsMetadataStatus.NotFound);
    }

    /// <summary>Verifies that provider cancellation reaches the implementation and the worker stays available.</summary>
    [Fact]
    public async Task GetMetadataAsync_CancelledCall_CancelsProviderAndKeepsWorkerAlive()
    {
        // Arrange
        await using var worker = await StartAsync();
        var metadata = new MetadataProvider.MetadataProviderClient(worker.Channel);
        await HandshakeAsync(worker);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(250));

        // Act
        var act = async () => await metadata.GetMetadataAsync(Request(ItemKind.Movie, "wait"), worker.Call(cancellation.Token));

        // Assert
        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.Cancelled);
        worker.HasExited.Should().BeFalse();
    }

    /// <summary>Verifies that provider exceptions map to a generic internal error and do not stop the worker.</summary>
    [Fact]
    public async Task GetMetadataAsync_ProviderThrows_ReturnsInternalAndWorkerRemainsAvailable()
    {
        // Arrange
        await using var worker = await StartAsync();
        var metadata = new MetadataProvider.MetadataProviderClient(worker.Channel);
        var control = new PluginWorker.PluginWorkerClient(worker.Channel);
        await HandshakeAsync(worker);

        // Act
        var act = async () => await metadata.GetMetadataAsync(Request(ItemKind.Movie, "throw"), worker.Call(Cancel));

        // Assert
        var failure = (await act.Should().ThrowAsync<RpcException>()).Which;
        failure.StatusCode.Should().Be(StatusCode.Internal);
        failure.Status.Detail.Should().NotContain("worker-private-provider-detail");
        (await control.PingAsync(new PingRequest { Sequence = 7 }, worker.Call(Cancel))).Sequence.Should().Be(7);
    }

    /// <summary>Verifies that enricher exceptions map to a generic internal error and do not stop the worker.</summary>
    [Fact]
    public async Task Enrich_EnricherThrows_ReturnsInternalAndWorkerRemainsAvailable()
    {
        // Arrange
        await using var worker = await StartAsync();
        var client = new VideoMetadataEnricher.VideoMetadataEnricherClient(worker.Channel);
        var control = new PluginWorker.PluginWorkerClient(worker.Channel);
        await HandshakeAsync(worker);
        var request = EnrichRequest("throw-enricher");

        // Act
        var act = async () => await client.EnrichAsync(request, worker.Call(Cancel));

        // Assert
        var failure = (await act.Should().ThrowAsync<RpcException>()).Which;
        failure.StatusCode.Should().Be(StatusCode.Internal);
        failure.Status.Detail.Should().NotContain("worker-private-enricher-detail");
        (await control.PingAsync(new PingRequest { Sequence = 8 }, worker.Call(Cancel))).Sequence.Should().Be(8);
    }

    /// <summary>Verifies that cancellation reaches the video enricher.</summary>
    [Fact]
    public async Task Enrich_CancelledCall_CancelsEnricherAndKeepsWorkerAlive()
    {
        // Arrange
        await using var worker = await StartAsync();
        var client = new VideoMetadataEnricher.VideoMetadataEnricherClient(worker.Channel);
        await HandshakeAsync(worker);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(250));

        // Act
        var act = async () => await client.EnrichAsync(EnrichRequest("wait-enricher"), worker.Call(cancellation.Token));

        // Assert
        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.Cancelled);
        worker.HasExited.Should().BeFalse();
    }

    /// <summary>Verifies that metadata returned by the worker is the provider result.</summary>
    [Fact]
    public async Task GetMetadataAsync_FoundResult_PreservesTheGeneratedTitle()
    {
        // Arrange
        await using var worker = await StartAsync();
        var metadata = new MetadataProvider.MetadataProviderClient(worker.Channel);
        await HandshakeAsync(worker);
        var title = _faker.Commerce.ProductName();

        // Act
        var result = await metadata.GetMetadataAsync(Request(ItemKind.Movie, title), worker.Call(Cancel));

        // Assert
        var answer = MetadataMessages.FromMessage(result);
        answer.IsFound.Should().BeTrue();
        answer.Metadata?.Title.Should().Be(title);
    }

    private static async Task HandshakeAsync(WorkerProcess worker)
    {
        var offer = Offer(new Capability { Name = WorkerProtocol.MetadataProviderCapability, Version = 1 },
            new Capability { Name = WorkerProtocol.VideoEnricherCapability, Version = 1 });
        var answer = await new PluginWorker.PluginWorkerClient(worker.Channel).HandshakeAsync(offer, worker.Call(Cancel));
        Handshakes.Check(offer, answer).Should().BeNull();
    }

    private static GetMetadataRequest Request(ItemKind kind, string title) => new()
    {
        Provider = "test_provider",
        Request = MetadataMessages.ToMessage(new MetadataRequestContract(new ItemIdentityContract(kind, title))),
    };

    private static EnrichRequest EnrichRequest(string title) => new()
    {
        Request = MetadataMessages.ToMessage(new MetadataRequestContract(new ItemIdentityContract(ItemKind.Movie, title))),
        Metadata = MetadataMessages.ToMessage(new Stratos.Plugin.Abstractions.Metadata.ItemMetadata { Title = title }),
    };
}
