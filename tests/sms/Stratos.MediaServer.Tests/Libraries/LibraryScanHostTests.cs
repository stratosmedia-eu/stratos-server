// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Scanning;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Plugins;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Libraries;

/// <summary>
/// The library scan in the real host (LIB-03): SQLite, the local storage provider, and files on disk. A small test plugin
/// stands in for the Video plugin, whose resolver is wired to the naming parser in VID-01.
/// </summary>
public sealed class LibraryScanHostTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-scan-{Guid.NewGuid():N}");

    /// <summary>Creates the folder the library reads.</summary>
    public LibraryScanHostTests() => Directory.CreateDirectory(_folder);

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
    /// Verifies a scan of a folder on disk end to end: the items appear in the library's item list, a rescan changes
    /// nothing, and an emptied folder is held back instead of marking the items missing.
    /// </summary>
    [Fact]
    public async Task ScanAsync_FolderOnDisk_CreatesItemsAndProtectsThemWhenEmptied()
    {
        // Arrange
        foreach (var name in new[] { "Arrival (2016).mkv", "Dune (2021).mkv", "readme.txt" })
        {
            await File.WriteAllTextAsync(Path.Combine(_folder, name), "not really a video", Cancel);
        }

        using var host = TestHost.Create([new ScanTestPlugin()]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        using var created = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries",
            new CreateLibraryRequest("Filmovi", MediaType.Video, [new LibraryRootDto(StorageKind.Local, _folder)], Stratos.Sdk.Libraries.LibraryContent.Films),
            StratosJson.Options,
            Cancel);
        var library = (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;

        // Act
        var first = await ScanAsync(running, library.Id);
        var listed = await running.Client.GetFromJsonAsync<Stratos.Sdk.Paging.PagedResult<Stratos.Sdk.Items.MediaItemSummaryDto>>(
            $"/api/v1/libraries/{library.Id}/items", StratosJson.Options, Cancel);
        var second = await ScanAsync(running, library.Id);
        foreach (var file in Directory.EnumerateFiles(_folder))
        {
            File.Delete(file);
        }

        var emptied = await ScanAsync(running, library.Id);

        // Assert
        first.Added.Should().Be(2);
        listed!.Items.Select(item => item.Title).Should().Equal("Arrival (2016)", "Dune (2021)");
        second.Should().BeEquivalentTo(new ScanSummary(0, 0, 0, 0, 0, 0, [], [], 0, []));
        emptied.HeldBackRoots.Should().ContainSingle();
        emptied.MarkedMissing.Should().Be(0);
        await using var scope = running.App.Services.CreateAsyncScope();
        var files = await scope.ServiceProvider.GetRequiredService<IScanStore>().ListFilesAsync(library.Roots![0].Id!.Value, Cancel);
        files.Should().HaveCount(2).And.OnlyContain(file => file.MissingSince == null && file.SizeBytes == 18);
    }

    private static async Task<ScanSummary> ScanAsync(RunningHost running, Guid libraryId)
    {
        await using var scope = running.App.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<LibraryScanService>().ScanAsync(new ScanRequest(libraryId), Cancel);
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.ToString() : null);
        return result.Value;
    }

    /// <summary>A Video domain provider that takes every <c>.mkv</c> file as a movie named after the file.</summary>
    private sealed class ScanTestPlugin : IStratosPlugin
    {
        public PluginDescriptor Descriptor { get; } = new("scan_test", "Scan test", "1.0.0", PluginKind.DomainProvider, MediaType.Video);

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddSingleton<IMediaScanner, Scanner>();
            services.AddSingleton<IItemResolver, Resolver>();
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
}
