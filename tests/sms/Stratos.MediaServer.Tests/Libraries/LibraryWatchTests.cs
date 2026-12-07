// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.Http.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Core.Events;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Plugins;
using Stratos.Sdk.Serialization;
using Stratos.Storage.Local;

namespace Stratos.MediaServer.Tests.Libraries;

/// <summary>
/// The file watcher in the real host (LIB-04 acceptance): SQLite, the local storage provider and watcher, and files on
/// disk, with a short quiet time. A small test plugin stands in for the Video plugin.
/// </summary>
public sealed class LibraryWatchTests : IDisposable
{
    private static readonly TimeSpan _debounce = TimeSpan.FromMilliseconds(500);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-watch-{Guid.NewGuid():N}");

    /// <summary>Creates the folder the library reads.</summary>
    public LibraryWatchTests() => Directory.CreateDirectory(Path.Combine(_folder, "Films"));

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>
    /// Verifies that a file added to a watched folder produces an <see cref="ItemAdded"/> event after the quiet time,
    /// using awaited signals from the filesystem watcher and item event.
    /// </summary>
    [Fact]
    public async Task FileAdded_WatchedFolder_PublishesItemAddedWithinDebounceWindow()
    {
        // Arrange
        var plugin = new WatchTestPlugin();
        var watcher = new SignalingLocalStorageWatcher();
        using var host = TestHost.Create(
            [plugin],
            "--Stratos:Scan:Watch=true",
            $"--Stratos:Scan:WatchDebounce={_debounce}",
            "--Stratos:Scan:WatchRefreshInterval=00:00:00.100");
        host.Builder.Services.Replace(ServiceDescriptor.Singleton<IStorageWatcher>(watcher));
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        using var created = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries",
            new CreateLibraryRequest("Filmovi", MediaType.Video, [new LibraryRootDto(StorageKind.Local, _folder)], Stratos.Sdk.Libraries.LibraryContent.Films),
            StratosJson.Options,
            Cancel);
        var library = await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel) ?? throw new InvalidOperationException("No library in the response.");
        await watcher.WatchingStarted.WaitAsync(TimeSpan.FromSeconds(10), Cancel);

        // Act
        await File.WriteAllTextAsync(Path.Combine(_folder, "Films", "Arrival (2016).mkv"), "not really a video", Cancel);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        await watcher.ChangeObserved.WaitAsync(timeout.Token);
        var added = await plugin.Added.Reader.ReadAsync(timeout.Token);

        // Assert
        added.LibraryId.Should().Be(library.Id);
        var listed = await running.Client.GetFromJsonAsync<Stratos.Sdk.Paging.PagedResult<Stratos.Sdk.Items.MediaItemSummaryDto>>(
            $"/api/v1/libraries/{library.Id}/items", StratosJson.Options, Cancel);
        listed.Should().NotBeNull();

        listed.Items.Select(item => item.Title).Should().Contain("Arrival (2016)");
    }

    /// <summary>A Video domain provider that takes every <c>.mkv</c> file as a movie, and collects the added items.</summary>
    private sealed class WatchTestPlugin : IStratosPlugin, IEventSubscriber<ItemAdded>
    {
        public Channel<ItemAdded> Added { get; } = Channel.CreateUnbounded<ItemAdded>();

        public PluginDescriptor Descriptor { get; } = new("watch_test", "Watch test", "1.0.0", PluginKind.DomainProvider, MediaType.Video);

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddSingleton<IMediaScanner, Scanner>();
            services.AddSingleton<IItemResolver, Resolver>();
            services.AddSingleton<IEventSubscriber<ItemAdded>>(this);
        }

        public Task HandleAsync(ItemAdded domainEvent, CancellationToken cancellationToken = default)
        {
            Added.Writer.TryWrite(domainEvent);
            return Task.CompletedTask;
        }

        private sealed class Scanner : IMediaScanner
        {
            public MediaType MediaType => MediaType.Video;

            public ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default) =>
                ValueTask.FromResult(entry.IsDirectory ? ScanDecision.Descend
                    : entry.Name.EndsWith(".mkv", StringComparison.Ordinal) ? ScanDecision.Resolve
                    : ScanDecision.Skip);
        }

        private sealed class Resolver : IItemResolver
        {
            public MediaType MediaType => MediaType.Video;

            public ValueTask<ItemResolution?> ResolveAsync(ScanEntry entry, CancellationToken cancellationToken = default) =>
                ValueTask.FromResult<ItemResolution?>(new ItemResolution(new ItemIdentity(ItemKind.Movie, Path.GetFileNameWithoutExtension(entry.Name))));
        }
    }

    private sealed class SignalingLocalStorageWatcher : IStorageWatcher
    {
        private readonly LocalStorageWatcher _inner = new();
        private readonly TaskCompletionSource _watchingStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _changeObserved = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public StorageKind Kind => StorageKind.Local;

        public Task WatchingStarted => _watchingStarted.Task;

        public Task ChangeObserved => _changeObserved.Task;

        public Result<IDisposable> Watch(StorageRoot root, Action<StorageChange> onChange)
        {
            var result = _inner.Watch(root, change =>
            {
                onChange(change);
                _changeObserved.TrySetResult();
            });
            if (result.IsSuccess)
            {
                _watchingStarted.TrySetResult();
            }

            return result;
        }
    }
}
