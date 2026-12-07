// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Inputs;
using Stratos.Sdk.Libraries;
using Stratos.Storage.Local;

namespace Stratos.MediaServer.MediaInputs;

/// <summary>
/// Resolves files for FFmpeg (NSRC-04): a local root gives the file's path, any other root a lease on the loopback
/// media listener.
/// </summary>
internal sealed class MediaInputResolver : IMediaInputResolver
{
    private readonly Dictionary<StorageKind, IStorageProvider> _providers;
    private readonly LoopbackMediaLeases _leases;
    private readonly LoopbackMediaServer _server;

    /// <summary>Initializes a new instance of the <see cref="MediaInputResolver"/> class.</summary>
    /// <param name="providers">The storage providers.</param>
    /// <param name="leases">The open leases.</param>
    /// <param name="server">The loopback media listener.</param>
    public MediaInputResolver(IEnumerable<IStorageProvider> providers, LoopbackMediaLeases leases, LoopbackMediaServer server)
    {
        _providers = providers.ToDictionary(provider => provider.Kind);
        _leases = leases;
        _server = server;
    }

    /// <inheritdoc/>
    public async Task<Result<MediaInputLease>> ResolveAsync(
        StorageRoot root,
        string path,
        TimeSpan? lifetime = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(path);
        var span = lifetime ?? IMediaInputResolver.DefaultLifetime;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(span, TimeSpan.Zero, nameof(lifetime));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(span, IMediaInputResolver.MaxLifetime, nameof(lifetime));
        if (!_providers.TryGetValue(root.Kind, out var provider))
        {
            throw new ArgumentException($"No storage provider reads roots of kind '{root.Kind}'.", nameof(root));
        }

        // The provider's answer first, so a missing file or an offline share is the same error for every kind.
        var entry = await provider.StatAsync(root, path, cancellationToken);
        if (entry.IsFailure)
        {
            return entry.Error;
        }

        if (entry.Value.IsDirectory)
        {
            return StorageErrors.NotAFile;
        }

        if (root.Kind == StorageKind.Local)
        {
            // The path the links finally lead to, checked to lie inside the root, so FFmpeg reads what was checked (SEC-06).
            var fullPath = await Task.Run(() => LocalStorageProvider.GetFinalPath(root, path), cancellationToken);
            return fullPath.IsFailure ? fullPath.Error : new MediaInputLease(MediaInput.FromFile(fullPath.Value));
        }

        var baseAddress = await _server.GetBaseAddressAsync(cancellationToken);
        var lease = _leases.Issue(root, path, span);
        return new MediaInputLease(MediaInput.FromLoopbackUrl(LoopbackMediaEndpoint.UrlFor(baseAddress, lease)), () => _leases.Revoke(lease));
    }
}
