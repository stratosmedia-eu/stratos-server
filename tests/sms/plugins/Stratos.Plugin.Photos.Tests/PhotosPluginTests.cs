// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using Stratos.Core.Database;
using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Plugin.Abstractions.Migrations;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Photos.Data;
using Stratos.Plugin.Photos.Data.Postgres;
using Stratos.Plugin.Photos.Data.Sqlite;
using Stratos.Plugin.Photos.Queries;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Photos.Tests;

/// <summary>Tests for <see cref="PhotosPlugin"/>: off by default, its registrations, migrations, and scanning (PHOTO-01).</summary>
public sealed class PhotosPluginTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that the plugin is the photo domain provider and is off unless a server turns it on.</summary>
    [Fact]
    public void Descriptor_Default_IsThePhotoDomainProviderOffByDefault()
    {
        // Act
        var descriptor = new PhotosPlugin().Descriptor;

        // Assert
        descriptor.Id.Should().Be("photos");
        descriptor.Kind.Should().Be(PluginKind.DomainProvider);
        descriptor.MediaType.Should().Be(MediaType.Photo);
        descriptor.EnabledByDefault.Should().BeFalse();
    }

    /// <summary>Verifies that the plugin registers store, queries, scanning, the thumbnail reader, and both stages.</summary>
    [Fact]
    public void ConfigureServices_Default_RegistersEverything()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton(Substitute.For<IDbConnectionFactory>());
        services.AddSingleton(Options.Create(new DatabaseOptions { Provider = "postgres" }));
        services.AddSingleton(Substitute.For<IMediaItemRepository>());
        services.AddSingleton(Substitute.For<IItemImageStore>());
        services.AddSingleton(Substitute.For<IImageIngestor>());
        services.AddSingleton(Substitute.For<IStorageProvider>());
        services.AddSingleton(Substitute.For<IStorageRootResolver>());

        // Act
        new PhotosPlugin().ConfigureServices(services, new ConfigurationBuilder().Build());
        using var built = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = built.CreateScope();

        // Assert
        built.GetRequiredService<IPhotoStore>().Should().BeOfType<PhotoStore>();
        built.GetRequiredService<IPhotoQueries>().Should().BeOfType<PhotoQueries>();
        built.GetRequiredService<PhotoSql>().Provider.Should().Be("postgres");
        built.GetServices<IEmbeddedImageReader>().Should().ContainSingle().Which.CanRead("a/IMG_0001.HEIC").Should().BeTrue();
        scope.ServiceProvider.GetServices<IScanStage>().Select(stage => stage.Phase).Should().Equal(ScanPhase.FetchingMetadata, ScanPhase.FetchingImages);
    }

    /// <summary>Verifies that both providers embed the same migration scripts (D-15) and both dialects use the same parameters.</summary>
    [Fact]
    public void Migrations_BothProviders_MatchScriptsAndParameters()
    {
        // Arrange
        var assembly = typeof(PhotosPlugin).Assembly;
        static IEnumerable<string> Parameters(string? statement) =>
            System.Text.RegularExpressions.Regex.Matches(statement ?? string.Empty, @"@\w+").Select(match => match.Value).Distinct().Order(StringComparer.Ordinal);

        // Act
        var postgres = PluginMigrations.GetScriptNames(assembly, PostgresPhotoSql.ProviderName).Select(Path.GetExtension);
        var scripts = PluginMigrations.GetScriptNames(assembly, PostgresPhotoSql.ProviderName)
            .Select(name => name[PluginMigrations.GetResourcePrefix(assembly, PostgresPhotoSql.ProviderName).Length..]);
        var sqliteScripts = PluginMigrations.GetScriptNames(assembly, SqlitePhotoSql.ProviderName)
            .Select(name => name[PluginMigrations.GetResourcePrefix(assembly, SqlitePhotoSql.ProviderName).Length..]);
        var differences = typeof(PhotoSql).GetProperties()
            .Where(property => property.PropertyType == typeof(string) && property.Name != nameof(PhotoSql.Provider))
            .Where(property => !Parameters(property.GetValue(PostgresPhotoSql.Instance) as string).SequenceEqual(Parameters(property.GetValue(SqlitePhotoSql.Instance) as string)))
            .Select(property => property.Name);

        // Assert
        postgres.Should().NotBeEmpty();
        scripts.Should().Contain("0001_create_photos.sql").And.Equal(sqliteScripts);
        differences.Should().BeEmpty();
    }

    /// <summary>Verifies that pictures and camera videos are photos, in the album of their folder, and other files are skipped.</summary>
    [Fact]
    public async Task Scanning_Files_ArePhotosInTheirFolderAlbum()
    {
        // Arrange
        var resolver = new Scanning.PhotoItemResolver();
        var scanner = new Scanning.PhotoScanner();

        // Act
        var inAlbum = await resolver.ResolveAsync(new ScanEntry("2024 Dubrovnik/IMG_0001.HEIC", false), Cancel);
        var video = await resolver.ResolveAsync(new ScanEntry("2024 Dubrovnik/clip.MOV", false), Cancel);
        var loose = await resolver.ResolveAsync(new ScanEntry("selfie.jpg", false), Cancel);

        // Assert
        inAlbum.Should().BeOfType<ItemResolution>().Which.Item.Should().Be(new ItemIdentity(ItemKind.Photo, "IMG_0001") { Parent = new ItemIdentity(ItemKind.PhotoAlbum, "2024 Dubrovnik") });
        video.Should().BeOfType<ItemResolution>().Which.Item.Kind.Should().Be(ItemKind.Photo);
        loose.Should().BeOfType<ItemResolution>().Which.Item.Parent.Should().BeNull();
        (await resolver.ResolveAsync(new ScanEntry("notes.txt", false), Cancel)).Should().BeNull();
        (await scanner.InspectAsync(new ScanEntry("@eaDir", true), Cancel)).Should().Be(ScanDecision.Skip);
        (await scanner.InspectAsync(new ScanEntry("2024/IMG_1.jpeg", false), Cancel)).Should().Be(ScanDecision.Resolve);
        (await scanner.InspectAsync(new ScanEntry("2024/IMG_1.xmp", false), Cancel)).Should().Be(ScanDecision.Skip);
    }
}
