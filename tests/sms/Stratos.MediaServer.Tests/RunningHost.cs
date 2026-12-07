// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Builder;

namespace Stratos.MediaServer.Tests;

/// <summary>A started host and an <see cref="HttpClient"/> that talks to it.</summary>
/// <param name="App">The running application.</param>
/// <param name="Client">A client whose base address is the host's loopback address.</param>
internal sealed record RunningHost(WebApplication App, HttpClient Client) : IAsyncDisposable
{
    /// <summary>
    /// Creates another client for the host, without <see cref="Client"/>'s headers: for a second caller (a guest, an
    /// anonymous request). Like <see cref="Client"/> it sends administration routes to the administration port.
    /// </summary>
    /// <returns>The client; the caller disposes it.</returns>
    public HttpClient NewClient() => new(new AdminPortRoutingHandler(App)) { BaseAddress = Client.BaseAddress };

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await App.StopAsync();
        await App.DisposeAsync();
    }
}
