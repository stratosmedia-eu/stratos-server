// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Video;
using Stratos.Plugin.Worker;
using Stratos.Sdk;

return await WorkerHost.RunAsync(new WorkerDefinition("worker_test", "1.0.0",
    [new WorkerMetadataProvider(new TestProvider(), [ItemKind.Movie])],
    [new TestEnricher()]));

internal sealed class TestProvider : IMetadataProvider
{
    public string Name => "test_provider";
    public MediaType MediaType => MediaType.Video;
    public bool Supports(ItemKind kind) => kind == ItemKind.Movie;

    public async Task<MetadataResult> GetMetadataAsync(MetadataRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Item.Title == "throw")
        {
            throw new InvalidOperationException("worker-private-provider-detail");
        }

        if (request.Item.Title == "wait")
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        return MetadataResult.Found(new ItemMetadata { Title = request.Item.Title });
    }
}

internal sealed class TestEnricher : IVideoMetadataEnricher
{
    public async Task<ItemMetadata> EnrichAsync(MetadataRequest request, ItemMetadata metadata, CancellationToken cancellationToken = default)
    {
        if (request.Item.Title == "throw-enricher")
        {
            throw new InvalidOperationException("worker-private-enricher-detail");
        }

        if (request.Item.Title == "wait-enricher")
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return metadata;
    }
}
