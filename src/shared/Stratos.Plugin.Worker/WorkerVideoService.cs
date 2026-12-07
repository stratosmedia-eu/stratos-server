// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Grpc.Core;
using Stratos.Plugin.Protocol;
using Stratos.Plugin.Protocol.V1;
using Microsoft.Extensions.Logging;

namespace Stratos.Plugin.Worker;

internal sealed partial class WorkerVideoService(WorkerDefinition definition, ILogger<WorkerVideoService> logger) : VideoMetadataEnricher.VideoMetadataEnricherBase
{
    /// <inheritdoc/>
    public override async Task<EnrichResponse> Enrich(EnrichRequest request, ServerCallContext context)
    {
        if (request.Request is null || request.Metadata is null) throw new RpcException(new Status(StatusCode.InvalidArgument, "An item and its metadata are required."));
        Abstractions.Metadata.MetadataRequest asked;
        Abstractions.Metadata.ItemMetadata metadata;
        try
        {
            asked = MetadataMessages.FromMessage(request.Request);
            metadata = MetadataMessages.FromMessage(request.Metadata);
        }
        catch (FormatException) { throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid enrichment request.")); }
        foreach (var enricher in definition.VideoEnrichers ?? [])
        {
            try { metadata = await enricher.EnrichAsync(asked, metadata, context.CancellationToken); }
            catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested) { throw; }
            catch (Exception exception)
            {
                LogEnricherFailure(enricher.GetType().FullName ?? enricher.GetType().Name, exception);
                throw new RpcException(new Status(StatusCode.Internal, "The worker enricher failed."));
            }
        }
        try
        {
            var reply = MetadataMessages.ToMessage(metadata);
            _ = MetadataMessages.FromMessage(reply);
            return new EnrichResponse { Metadata = reply };
        }
        catch (FormatException) { throw new RpcException(new Status(StatusCode.Internal, "The worker returned invalid metadata.")); }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Video metadata enricher {EnricherType} failed.")]
    private partial void LogEnricherFailure(string enricherType, Exception exception);
}
