// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Grpc.Core;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Protocol.V1;
using Stratos.Sdk;

namespace Stratos.Plugin.Protocol.SampleWorker;

/// <summary>
/// The <c>MetadataProvider</c> service of the sample: one provider, <c>sample</c>, that knows a single film, written
/// against the Abstractions contracts and translated with <see cref="MetadataMessages"/>.
/// </summary>
internal sealed class SampleMetadataService : MetadataProvider.MetadataProviderBase
{
    /// <summary>The provider's name.</summary>
    public const string ProviderName = "sample";

    /// <summary>The one title the provider knows.</summary>
    public const string KnownTitle = "Metropolis";

    /// <inheritdoc/>
    public override Task<ListProvidersResponse> ListProviders(ListProvidersRequest request, ServerCallContext context)
    {
        var provider = new ProviderInfo { Name = ProviderName, MediaType = MetadataMessages.ToMessage(Sdk.MediaType.Video) };
        provider.SupportedKinds.Add(ItemKind.Movie.Value);
        var response = new ListProvidersResponse();
        response.Providers.Add(provider);
        return Task.FromResult(response);
    }

    /// <inheritdoc/>
    public override Task<GetMetadataResponse> GetMetadata(GetMetadataRequest request, ServerCallContext context)
    {
        if (request.Provider != ProviderName || request.Request is null)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Unknown provider or no request."));
        }

        Abstractions.Metadata.MetadataRequest asked;
        try
        {
            asked = MetadataMessages.FromMessage(request.Request);
        }
        catch (FormatException invalid)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, invalid.Message));
        }

        var result = asked.Item.Kind == ItemKind.Movie && asked.Item.Title == KnownTitle
            ? MetadataResult.Found(new Abstractions.Metadata.ItemMetadata { Title = KnownTitle, Year = 1927, RuntimeMs = 9_180_000, Genres = ["Science Fiction"] })
            : MetadataResult.NotFound();
        return Task.FromResult(MetadataMessages.ToMessage(result));
    }
}
