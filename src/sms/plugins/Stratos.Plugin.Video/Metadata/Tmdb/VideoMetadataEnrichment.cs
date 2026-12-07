// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging;
using Stratos.Core.Plugins;
using Stratos.Plugin.Abstractions.Extensions;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Video;

namespace Stratos.Plugin.Video.Metadata.Tmdb;

/// <summary>
/// Runs the <see cref="IVideoMetadataEnricher"/> extensions over a metadata result, one after the other in
/// priority order, each through the <see cref="IExtensionInvoker"/> so that a slow or failing enricher is
/// skipped and the others still run.
/// </summary>
/// <remarks>
/// Scoped, because <see cref="IExtensionProvider{TExtension}"/> is. The enrichers of other plugins are
/// untrusted code: a timeout, an exception, or a quarantine leaves the metadata as it was before that enricher.
/// </remarks>
internal sealed partial class VideoMetadataEnrichment(
    IExtensionProvider<IVideoMetadataEnricher> enrichers,
    IExtensionInvoker invoker,
    ILogger<VideoMetadataEnrichment> logger)
{
    /// <summary>Passes the metadata through every enricher.</summary>
    /// <param name="request">Which item the metadata belongs to.</param>
    /// <param name="metadata">The metadata so far.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The metadata after the enrichers that succeeded; <paramref name="metadata"/> itself when there are none.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<ItemMetadata> EnrichAsync(MetadataRequest request, ItemMetadata metadata, CancellationToken cancellationToken)
    {
        var current = metadata;
        foreach (var enricher in enrichers.Extensions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var before = current;
            var result = await invoker
                .InvokeAsync(enricher, (extension, token) => extension.EnrichAsync(request, before, token), cancellationToken)
                .ConfigureAwait(false);
            if (result.IsSuccess)
            {
                current = result.Value;
            }
            else
            {
                LogEnricherSkipped(enricher.GetType().Name, result.Error.Code);
            }
        }

        return current;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The video metadata enricher {Enricher} was skipped: {ErrorCode}.")]
    private partial void LogEnricherSkipped(string enricher, string errorCode);
}
