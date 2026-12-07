// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Grpc.Core;
using Microsoft.Extensions.Hosting;
using Stratos.Plugin.Protocol.V1;

namespace Stratos.Plugin.Protocol.SampleWorker;

/// <summary>The <c>PluginWorker</c> service of the sample: handshake, ping, shutdown.</summary>
/// <param name="session">The session of this launch.</param>
/// <param name="lifetime">Stops the process after a shutdown has been answered.</param>
internal sealed class SampleWorkerService(WorkerSession session, IHostApplicationLifetime lifetime) : PluginWorker.PluginWorkerBase
{
    /// <summary>The sample's plugin identifier.</summary>
    public const string PluginId = "sample_worker";

    /// <summary>The sample's version.</summary>
    public const string PluginVersion = "1.0.0";

    private static readonly Capability[] _implemented =
    [
        new() { Name = WorkerProtocol.MetadataProviderCapability, Version = 1 },
    ];

    /// <inheritdoc/>
    public override Task<HandshakeResponse> Handshake(HandshakeRequest request, ServerCallContext context)
    {
        var answer = Handshakes.Answer(request, PluginId, PluginVersion, [WorkerProtocol.Version], _implemented)
            ?? throw new RpcException(new Status(StatusCode.FailedPrecondition, "No common protocol version."));
        return session.TryComplete(answer)
            ? Task.FromResult(answer)
            : throw new RpcException(new Status(StatusCode.FailedPrecondition, "The handshake was already made."));
    }

    /// <inheritdoc/>
    public override Task<PingResponse> Ping(PingRequest request, ServerCallContext context) =>
        Task.FromResult(new PingResponse { Sequence = request.Sequence });

    /// <inheritdoc/>
    public override Task<ShutdownResponse> Shutdown(ShutdownRequest request, ServerCallContext context)
    {
        // Answer first, then stop: the host waits for the answer before it waits for the exit.
        context.GetHttpContext().Response.OnCompleted(() =>
        {
            lifetime.StopApplication();
            return Task.CompletedTask;
        });
        return Task.FromResult(new ShutdownResponse());
    }
}
