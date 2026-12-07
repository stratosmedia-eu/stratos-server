// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Grpc.Core;
using Microsoft.Extensions.Hosting;
using Stratos.Plugin.Protocol;
using Stratos.Plugin.Protocol.V1;

namespace Stratos.Plugin.Worker;

internal sealed class WorkerControlService(WorkerDefinition definition, WorkerSession session, IHostApplicationLifetime lifetime) : PluginWorker.PluginWorkerBase
{
    /// <inheritdoc/>
    public override Task<HandshakeResponse> Handshake(HandshakeRequest request, ServerCallContext context)
    {
        var capabilities = new List<Capability>();
        if (definition.Providers.Count > 0) capabilities.Add(new Capability { Name = WorkerProtocol.MetadataProviderCapability, Version = 1 });
        if (definition.VideoEnrichers is { Count: > 0 }) capabilities.Add(new Capability { Name = WorkerProtocol.VideoEnricherCapability, Version = 1 });
        var answer = Handshakes.Answer(request, definition.PluginId, definition.PluginVersion, [WorkerProtocol.Version], capabilities)
            ?? throw new RpcException(new Status(StatusCode.FailedPrecondition, "No supported protocol version was offered."));
        if (!session.TryComplete(answer)) throw new RpcException(new Status(StatusCode.FailedPrecondition, "A handshake is already complete."));
        return Task.FromResult(answer);
    }
    /// <inheritdoc/>
    public override Task<PingResponse> Ping(PingRequest request, ServerCallContext context) => Task.FromResult(new PingResponse { Sequence = request.Sequence });
    /// <inheritdoc/>
    public override Task<ShutdownResponse> Shutdown(ShutdownRequest request, ServerCallContext context)
    {
        context.GetHttpContext().Response.OnCompleted(() => { lifetime.StopApplication(); return Task.CompletedTask; });
        return Task.FromResult(new ShutdownResponse());
    }
}
