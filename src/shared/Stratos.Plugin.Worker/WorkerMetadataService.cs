// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Grpc.Core;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Protocol;
using Stratos.Plugin.Protocol.V1;
using Microsoft.Extensions.Logging;

namespace Stratos.Plugin.Worker;

internal sealed partial class WorkerMetadataService(WorkerDefinition definition, ILogger<WorkerMetadataService> logger) : MetadataProvider.MetadataProviderBase
{
    /// <inheritdoc/>
    public override Task<ListProvidersResponse> ListProviders(ListProvidersRequest request, ServerCallContext context)
    {
        var response = new ListProvidersResponse();
        response.Providers.AddRange(definition.Providers.Select(WorkerHost.Describe));
        return Task.FromResult(response);
    }

    /// <inheritdoc/>
    public override async Task<GetMetadataResponse> GetMetadata(GetMetadataRequest request, ServerCallContext context)
    {
        var registration = definition.Providers.FirstOrDefault(provider => provider.Provider.Name == request.Provider);
        if (registration is null || request.Request is null) throw new RpcException(new Status(StatusCode.InvalidArgument, "A known provider and a request are required."));
        Abstractions.Metadata.MetadataRequest asked;
        try { asked = MetadataMessages.FromMessage(request.Request); }
        catch (FormatException) { throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid metadata request.")); }
        try
        {
            var result = registration.Kinds.Contains(asked.Item.Kind)
                ? await registration.Provider.GetMetadataAsync(asked, context.CancellationToken)
                : MetadataResult.NotFound();
            var reply = MetadataMessages.ToMessage(result);
            _ = MetadataMessages.FromMessage(reply);
            return reply;
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception) // Plugin execution boundary: neither exceptions nor a provider's private details cross it.
        {
            LogProviderFailure(registration.Provider.Name, exception);
            throw new RpcException(new Status(StatusCode.Internal, "The worker provider failed."));
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Metadata provider {ProviderName} failed.")]
    private partial void LogProviderFailure(string providerName, Exception exception);
}
