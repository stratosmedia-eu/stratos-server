// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Podcasts.Discovery;

// GuardedHttp checks addresses on every hop; this also keeps redirects within the one consented directory origin.
internal sealed class PodcastDirectoryOriginHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is not { Scheme: "https", Host: "itunes.apple.com", Port: 443 })
        {
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden));
        }

        return base.SendAsync(request, cancellationToken);
    }
}
