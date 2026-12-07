// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Ffmpeg;

/// <summary>Runs the discovery once and hands the same result to everyone.</summary>
internal sealed class FfmpegProvider : IFfmpegProvider
{
    private readonly Lazy<Task<FfmpegDiscovery>> _discovery;

    /// <summary>Creates the provider.</summary>
    /// <param name="locator">The locator that does the work on the first call.</param>
    public FfmpegProvider(FfmpegLocator locator)
    {
        // The discovery does not belong to the first caller, so it ignores that caller's token (the tools have their own timeout).
        _discovery = new Lazy<Task<FfmpegDiscovery>>(() => locator.DiscoverAsync(CancellationToken.None));
    }

    /// <inheritdoc/>
    public Task<FfmpegDiscovery> GetAsync(CancellationToken cancellationToken = default) =>
        _discovery.Value.WaitAsync(cancellationToken);
}
