// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Stratos.Core.Collections;
using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries;
using Stratos.Core.Plugins;
using Stratos.Core.Scanning;
using Stratos.Core.Subtitles;
using Stratos.Plugin.Abstractions.Extensions;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Abstractions.Video;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Video.Tests;

/// <summary>Tests the shell of the built-in Video plugin: its descriptor and its registrations.</summary>
public sealed class VideoPluginTests
{
    /// <summary>Verifies the identity the host lists: the video domain provider for <see cref="MediaType.Video"/>.</summary>
    [Fact]
    public void Descriptor_Default_IsTheVideoDomainProvider()
    {
        // Act
        var descriptor = new VideoPlugin().Descriptor;

        // Assert
        descriptor.Id.Should().Be("video");
        descriptor.Kind.Should().Be(PluginKind.DomainProvider);
        descriptor.MediaType.Should().Be(MediaType.Video);
        descriptor.DisplayName.Should().Be("Video");
    }

    /// <summary>Verifies that the plugin registers one scanner, one resolver, and the local and TMDb metadata providers for video.</summary>
    [Fact]
    public void ConfigureServices_Default_RegistersScannerResolverAndMetadataProvidersForVideo()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton(Substitute.For<IExtensionInvoker>());
        services.AddSingleton<IExtensionProvider<IVideoMetadataEnricher>>(new ExtensionProvider<IVideoMetadataEnricher>([]));
        services.AddSingleton(Substitute.For<ILibraryRepository>());
        services.AddSingleton(Substitute.For<IStorageRootResolver>());
        services.AddSingleton(Substitute.For<IMediaItemRepository>());
        services.AddSingleton(Substitute.For<IItemImageStore>());
        services.AddSingleton(Substitute.For<IImageIngestor>());
        services.AddSingleton(Substitute.For<IExternalSubtitleStore>());
        services.AddSingleton(Substitute.For<IDownloadedSubtitleFiles>());
        services.AddSingleton(Substitute.For<ICollectionAutomationStore>());
        services.AddSingleton(Substitute.For<Stratos.Core.People.IItemPeopleStore>());
        services.AddSingleton(Substitute.For<Stratos.Core.Items.Texts.IItemTextStore>());
        services.AddSingleton(Substitute.For<Stratos.Core.Scanning.IScanStore>());
        services.AddSingleton<Stratos.Core.Scanning.MetadataRefreshRequests>();

        // Act
        new VideoPlugin().ConfigureServices(services, new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

        // Assert
        provider.GetServices<IMediaScanner>().Should().ContainSingle().Which.MediaType.Should().Be(MediaType.Video);
        provider.GetServices<IItemResolver>().Should().ContainSingle().Which.MediaType.Should().Be(MediaType.Video);
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetServices<IMetadataProvider>().Select(metadata => metadata.Name).Should().BeEquivalentTo("local", "tmdb");
        scope.ServiceProvider.GetServices<IScanStage>().Select(stage => stage.Phase).Should().BeEquivalentTo([ScanPhase.Probing, ScanPhase.FetchingMetadata, ScanPhase.FetchingMetadata, ScanPhase.FetchingMetadata, ScanPhase.FetchingImages]); // collection, people (S6) and texts (VID-07)
    }

    /// <summary>Verifies that registering twice does not double the registrations.</summary>
    [Fact]
    public void ConfigureServices_CalledTwice_RegistersEachStubOnce()
    {
        // Arrange
        var services = new ServiceCollection();
        var plugin = new VideoPlugin();
        var configuration = new ConfigurationBuilder().Build();

        // Act
        plugin.ConfigureServices(services, configuration);
        var afterOnce = services.Count;
        plugin.ConfigureServices(services, configuration);

        // Assert
        services.Should().HaveCount(afterOnce);
    }
}
