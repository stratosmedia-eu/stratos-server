// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Grpc.Core;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Protocol.V1;

namespace Stratos.Plugin.Protocol.Conformance;

/// <summary>
/// What every worker must do, whatever its language (OOP-01, docs/plugins/protocol.md). A test project derives one class
/// per worker and returns how to start it from <see cref="Launch"/>; each test starts its own process.
/// </summary>
public abstract class WorkerConformanceContract
{
    /// <summary>The host version the suite claims in its handshakes.</summary>
    protected const string HostVersion = "1.0.0";

    private static readonly Capability _metadata = new() { Name = WorkerProtocol.MetadataProviderCapability, Version = 1 };
    private static readonly Capability _enricher = new() { Name = WorkerProtocol.VideoEnricherCapability, Version = 1 };

    /// <summary>Gets the token of the running test.</summary>
    protected static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Gets how to start the worker under test, or <c>null</c> to skip the suite (with <see cref="SkipReason"/>).</summary>
    protected abstract WorkerLaunch? Launch { get; }

    /// <summary>Gets why the suite is skipped when <see cref="Launch"/> is <c>null</c>.</summary>
    protected virtual string SkipReason => "No worker to test.";

    /// <summary>Verifies that the handshake answer keeps every rule: an offered version, the plugin's identity, only offered capabilities.</summary>
    [Fact]
    public async Task Handshake_StandardOffer_AnswersByTheRules()
    {
        // Arrange
        await using var worker = await StartAsync();
        var offer = Offer(_metadata, _enricher);

        // Act
        var answer = await Client(worker).HandshakeAsync(offer, worker.Call(Cancel));

        // Assert
        Handshakes.Check(offer, answer).Should().BeNull();
        answer.ProtocolVersion.Should().Be(WorkerProtocol.Version);
        PluginDescriptor.IsValidId(answer.PluginId).Should().BeTrue();
    }

    /// <summary>Verifies that a call without the launch token, or with another token, is refused as unauthenticated.</summary>
    /// <param name="token">The token sent: none, or a well-formed other one.</param>
    [Theory]
    [InlineData("")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task Handshake_WithoutTheLaunchToken_IsUnauthenticated(string token)
    {
        // Arrange
        await using var worker = await StartAsync();

        // Act
        var act = async () => await Client(worker).HandshakeAsync(Offer(_metadata), worker.Call(Cancel, token));

        // Assert
        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.Unauthenticated);
        (await Client(worker).HandshakeAsync(Offer(_metadata), worker.Call(Cancel))).PluginId.Should().NotBeEmpty("a refused call does not use up the handshake");
    }

    /// <summary>Verifies that nothing but the handshake answers before it, and that the handshake answers only once.</summary>
    [Fact]
    public async Task Calls_OutOfOrder_FailPrecondition()
    {
        // Arrange
        await using var worker = await StartAsync();
        var client = Client(worker);

        // Act
        var pingFirst = async () => await client.PingAsync(new PingRequest { Sequence = 1 }, worker.Call(Cancel));
        var pingFailure = await pingFirst.Should().ThrowAsync<RpcException>();
        await client.HandshakeAsync(Offer(_metadata), worker.Call(Cancel));
        var again = async () => await client.HandshakeAsync(Offer(_metadata), worker.Call(Cancel));

        // Assert
        pingFailure.Which.StatusCode.Should().Be(StatusCode.FailedPrecondition);
        (await again.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.FailedPrecondition);
    }

    /// <summary>Verifies that a host offering only protocol versions the worker does not speak is refused.</summary>
    [Fact]
    public async Task Handshake_NoCommonVersion_FailsPrecondition()
    {
        // Arrange
        await using var worker = await StartAsync();
        var offer = Offer(_metadata);
        offer.ProtocolVersions.Clear();
        offer.ProtocolVersions.Add(9999);

        // Act
        var act = async () => await Client(worker).HandshakeAsync(offer, worker.Call(Cancel));

        // Assert
        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.FailedPrecondition);
    }

    /// <summary>Verifies that capabilities the worker does not know are left out of the answer, never agreed.</summary>
    [Fact]
    public async Task Handshake_UnknownCapabilitiesOffered_AreNotAgreed()
    {
        // Arrange
        await using var worker = await StartAsync();
        var offer = Offer(_metadata, new Capability { Name = "stratos.conformance.unknown", Version = 1 }, new Capability { Name = _metadata.Name, Version = 9999 });

        // Act
        var answer = await Client(worker).HandshakeAsync(offer, worker.Call(Cancel));

        // Assert
        Handshakes.Check(offer, answer).Should().BeNull();
        answer.Capabilities.Should().NotContain(capability => capability.Name == "stratos.conformance.unknown" || capability.Version == 9999);
    }

    /// <summary>Verifies that a ping after the handshake answers with the same sequence number.</summary>
    [Fact]
    public async Task Ping_AfterHandshake_EchoesTheSequence()
    {
        // Arrange
        await using var worker = await StartAsync();
        var client = Client(worker);
        await client.HandshakeAsync(Offer(_metadata), worker.Call(Cancel));

        // Act
        var pong = await client.PingAsync(new PingRequest { Sequence = 42 }, worker.Call(Cancel));

        // Assert
        pong.Sequence.Should().Be(42);
    }

    /// <summary>Verifies that a service whose capability was not agreed is refused (or not served at all).</summary>
    [Fact]
    public async Task Capability_NotAgreed_IsRefused()
    {
        // Arrange
        await using var worker = await StartAsync();
        await Client(worker).HandshakeAsync(Offer(), worker.Call(Cancel));

        // Act
        var act = async () => await new MetadataProvider.MetadataProviderClient(worker.Channel).ListProvidersAsync(new ListProvidersRequest(), worker.Call(Cancel));

        // Assert
        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().BeOneOf(StatusCode.FailedPrecondition, StatusCode.Unimplemented);
    }

    /// <summary>Verifies that a worker answers a shutdown and then ends within the grace period.</summary>
    [Fact]
    public async Task Shutdown_AfterHandshake_EndsWithinGrace()
    {
        // Arrange
        await using var worker = await StartAsync();
        var client = Client(worker);
        await client.HandshakeAsync(Offer(_metadata), worker.Call(Cancel));

        // Act
        await client.ShutdownAsync(new ShutdownRequest { GraceMs = 3000 }, worker.Call(Cancel));
        var ended = await worker.WaitForExitAsync(TimeSpan.FromSeconds(5), Cancel);

        // Assert
        ended.Should().BeTrue("the worker exits within its grace period (plus the host's margin)");
    }

    /// <summary>
    /// Verifies the metadata capability when the worker agrees to it: valid providers, and an answer for each that a
    /// host can read (found, not found, or unavailable with a reason).
    /// </summary>
    [Fact]
    public async Task MetadataProvider_WhenAgreed_ListsValidProvidersAndAnswers()
    {
        // Arrange
        await using var worker = await StartAsync();
        var answer = await Client(worker).HandshakeAsync(Offer(_metadata), worker.Call(Cancel));
        Assert.SkipUnless(answer.Capabilities.Contains(_metadata), "The worker does not offer stratos.metadata.provider.");
        var metadata = new MetadataProvider.MetadataProviderClient(worker.Channel);

        // Act
        var providers = (await metadata.ListProvidersAsync(new ListProvidersRequest(), worker.Call(Cancel))).Providers;

        // Assert
        providers.Should().NotBeEmpty();
        providers.Select(provider => provider.Name).Should().OnlyHaveUniqueItems();
        foreach (var provider in providers)
        {
            var describe = () => MetadataMessages.FromMessage(provider);
            describe.Should().NotThrow("provider {0} must keep the rules of ProviderDescription", provider.Name);
            var request = new GetMetadataRequest
            {
                Provider = provider.Name,
                Request = new V1.MetadataRequest { Item = new V1.ItemIdentity { Kind = provider.SupportedKinds[0], Title = "Conformance" }, Language = "en" },
            };
            var reply = await metadata.GetMetadataAsync(request, worker.Call(Cancel));
            var read = () => MetadataMessages.FromMessage(reply);
            read.Should().NotThrow("the answer of provider {0} must be readable", provider.Name);
        }
    }

    /// <summary>Makes the standard offer: protocol version 1, the suite's host version, and the given capabilities.</summary>
    /// <param name="capabilities">The capabilities to offer.</param>
    /// <returns>The request.</returns>
    protected static HandshakeRequest Offer(params Capability[] capabilities)
    {
        var request = new HandshakeRequest { HostVersion = HostVersion };
        request.ProtocolVersions.Add(WorkerProtocol.Version);
        request.Offered.AddRange(capabilities);
        return request;
    }

    /// <summary>Starts the worker under test, or skips the test when there is none.</summary>
    /// <returns>The running worker.</returns>
    protected async Task<WorkerProcess> StartAsync()
    {
        var launch = Launch;
        if (launch is null)
        {
            Assert.Skip(SkipReason);
        }

        return await WorkerProcess.StartAsync(launch, Cancel);
    }

    private static PluginWorker.PluginWorkerClient Client(WorkerProcess worker) => new(worker.Channel);
}
