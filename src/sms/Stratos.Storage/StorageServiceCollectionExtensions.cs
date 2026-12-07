// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Core.Libraries;
using Stratos.Core.Storage;
using Stratos.Storage.Local;
using Stratos.Storage.Smb;

namespace Stratos.Storage;

/// <summary>Registers the storage providers.</summary>
public static class StorageServiceCollectionExtensions
{
    /// <summary>
    /// Registers one <see cref="IStorageProvider"/> per kind of root (local folders and SMB shares), each as
    /// a singleton. A consumer takes all of them and picks by <see cref="IStorageProvider.Kind"/>; the same goes for the
    /// <see cref="IStorageWriter"/> of each kind. Kinds that can be watched
    /// for changes (local folders) also get an <see cref="IStorageWatcher"/>.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <c>null</c>.</exception>
    public static IServiceCollection AddStratosStorage(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<LocalStorageProvider>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IStorageProvider, LocalStorageProvider>(
            provider => provider.GetRequiredService<LocalStorageProvider>()));
        services.TryAddSingleton(provider => new SmbStorageProvider(new SmbStorageOptions(), provider.GetRequiredService<TimeProvider>(),
            provider.GetService<Microsoft.Extensions.Logging.ILogger<SmbStorageProvider>>()));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IStorageProvider, SmbStorageProvider>(
            provider => provider.GetRequiredService<SmbStorageProvider>()));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IStorageWriter, LocalStorageProvider>(
            provider => provider.GetRequiredService<LocalStorageProvider>()));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IStorageWriter, SmbStorageProvider>(
            provider => provider.GetRequiredService<SmbStorageProvider>()));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IStorageWatcher, LocalStorageWatcher>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IStorageWatcher, SmbStorageWatcher>(
            provider => new SmbStorageWatcher(provider.GetRequiredService<SmbStorageProvider>())));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IStorageSpaceProvider, LocalStorageSpaceProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IStorageSpaceProvider, SmbStorageSpaceProvider>());
        services.TryAddSingleton<IDirectoryBrowser, LocalDirectoryBrowser>();
        services.TryAddSingleton<ILibraryPathGuard, LocalLibraryPathGuard>();
        return services;
    }
}
