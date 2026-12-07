// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Grpc.Core;
using Stratos.Plugin.Protocol.V1;

namespace Stratos.Plugin.Protocol.Tests;

/// <summary>Tests the call rules of <see cref="WorkerSession"/> without a process or a socket.</summary>
public sealed class WorkerSessionTests
{
    private const string Handshake = "/stratos.plugin.v1.PluginWorker/Handshake";
    private const string Ping = "/stratos.plugin.v1.PluginWorker/Ping";
    private const string ListProviders = "/stratos.plugin.v1.MetadataProvider/ListProviders";
    private const string Enrich = "/stratos.plugin.v1.VideoMetadataEnricher/Enrich";

    private readonly string _token = LaunchToken.Create();

    /// <summary>Verifies the order: only the handshake first, once; then the worker's own calls and the agreed capabilities only.</summary>
    [Fact]
    public void Admit_ThroughTheLifeOfALaunch_FollowsTheRules()
    {
        // Arrange
        var session = new WorkerSession(_token);
        var bearer = LaunchToken.ToAuthorization(_token);
        var answer = new HandshakeResponse { ProtocolVersion = 1, PluginId = "sample", PluginVersion = "1.0.0" };
        answer.Capabilities.Add(new Capability { Name = WorkerProtocol.MetadataProviderCapability, Version = 1 });

        // Act + Assert: before the handshake.
        session.Admit(Handshake, null).Should().Be(StatusCode.Unauthenticated);
        session.Admit(Ping, bearer).Should().Be(StatusCode.FailedPrecondition);
        session.Admit(ListProviders, bearer).Should().Be(StatusCode.FailedPrecondition);
        session.Admit(Handshake, bearer).Should().BeNull();

        // Act + Assert: after it.
        session.TryComplete(answer).Should().BeTrue();
        session.TryComplete(answer).Should().BeFalse();
        session.Admit(Handshake, bearer).Should().Be(StatusCode.FailedPrecondition);
        session.Admit(Ping, bearer).Should().BeNull();
        session.Admit(ListProviders, bearer).Should().BeNull();
        session.Admit(Enrich, bearer).Should().Be(StatusCode.FailedPrecondition, "the enricher was not agreed");
        session.Admit("/acme.Other/Call", bearer).Should().Be(StatusCode.Unimplemented);
        session.Admit(Ping, LaunchToken.ToAuthorization(LaunchToken.Create())).Should().Be(StatusCode.Unauthenticated);
    }

    /// <summary>Verifies that many handshakes at once complete exactly one.</summary>
    [Fact]
    public async Task TryComplete_ConcurrentHandshakes_OnlyOneWins()
    {
        // Arrange
        var session = new WorkerSession(_token);

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 32).Select(_ => Task.Run(
            () => session.TryComplete(new HandshakeResponse { ProtocolVersion = 1 }), TestContext.Current.CancellationToken)));

        // Assert
        results.Count(won => won).Should().Be(1);
    }

    /// <summary>Verifies that a session refuses a malformed launch token at once.</summary>
    [Fact]
    public void Create_MalformedToken_Throws()
    {
        // Act
        var act = () => new WorkerSession("not a token");

        // Assert
        act.Should().Throw<ArgumentException>();
    }
}
