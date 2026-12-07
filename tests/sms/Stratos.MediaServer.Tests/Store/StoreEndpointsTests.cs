// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSec.Cryptography;
using NSubstitute;
using Stratos.Core.Results;
using Stratos.Core.Store;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Store;

namespace Stratos.MediaServer.Tests.Store;

/// <summary>
/// Tests <c>/api/v1/store</c> (ORB-03, D-05): off by default; third-party stores added by URL only behind the warning,
/// listed in their own tab with their store and marked unverified, never in the Official tab; removed again.
/// </summary>
public sealed class StoreEndpointsTests : IDisposable
{
    private const string StoreUrl = "https://store.example.test/catalog.json";
    private readonly Key _key = Key.Create(SignatureAlgorithm.Ed25519);
    private readonly IStoreCatalogSource _source = Substitute.For<IStoreCatalogSource>();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose() => _key.Dispose();

    /// <summary>Verifies that the store is off by default, as in v1 deployments: no route exists.</summary>
    [Fact]
    public async Task Store_SwitchOff_AnswersNotFound()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        running.AuthorizeAsServerAdmin();

        // Act
        using var stores = await running.Client.GetAsync("/api/v1/store/third-party/stores", Cancel);
        using var official = await running.Client.GetAsync("/api/v1/store/official/packages", Cancel);

        // Assert
        stores.StatusCode.Should().Be(HttpStatusCode.NotFound);
        official.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Verifies the whole path: a new server has no third-party store; adding one without accepting the warning is
    /// refused and fetches nothing; with it, the store is added with the key that signed its catalog; its packages are
    /// in the Third-party stores tab with its name, unverified and out-of-process, and never in the Official tab; the
    /// tab's filters apply; the store is removed again.
    /// </summary>
    [Fact]
    public async Task ThirdPartyStore_AddListRemove_StaysInItsOwnTab()
    {
        // Arrange
        using var host = TestHost.Create("--Orbit:Enabled=true");
        host.Builder.Services.Replace(ServiceDescriptor.Singleton(_source));
        _source.FetchAsync(new Uri(StoreUrl), Arg.Any<CancellationToken>()).Returns(Signed());
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        var before = await running.Client.GetFromJsonAsync<IReadOnlyList<ThirdPartyStoreDto>>("/api/v1/store/third-party/stores", StratosJson.Options, Cancel);
        using var withoutWarning = await running.Client.PostAsJsonAsync("/api/v1/store/third-party/stores", new AddThirdPartyStoreRequest(StoreUrl, AcceptUnverified: false), StratosJson.Options, Cancel);
        var fetchedBeforeWarning = _source.ReceivedCalls().Count();
        using var added = await running.Client.PostAsJsonAsync("/api/v1/store/third-party/stores", new AddThirdPartyStoreRequest(StoreUrl, AcceptUnverified: true, Name: "Ana's store"), StratosJson.Options, Cancel);
        var store = await added.Content.ReadFromJsonAsync<ThirdPartyStoreDto>(StratosJson.Options, Cancel);
        var thirdParty = await running.Client.GetFromJsonAsync<ThirdPartyPackagesDto>("/api/v1/store/third-party/packages", StratosJson.Options, Cancel);
        var appsOnly = await running.Client.GetFromJsonAsync<ThirdPartyPackagesDto>("/api/v1/store/third-party/packages?type=app", StratosJson.Options, Cancel);
        var official = await running.Client.GetFromJsonAsync<OfficialPackagesDto>("/api/v1/store/official/packages", StratosJson.Options, Cancel);
        using var removed = await running.Client.DeleteAsync($"/api/v1/store/third-party/stores/{store?.Id}", Cancel);
        var after = await running.Client.GetFromJsonAsync<IReadOnlyList<ThirdPartyStoreDto>>("/api/v1/store/third-party/stores", StratosJson.Options, Cancel);

        // Assert
        before.Should().BeEmpty("no third-party store is ever preconfigured");
        withoutWarning.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        fetchedBeforeWarning.Should().Be(0, "nothing is fetched before the admin accepts the warning");
        added.StatusCode.Should().Be(HttpStatusCode.Created);
        store!.KeyIds.Should().Equal(CatalogKey.IdOf(_key.PublicKey.Export(KeyBlobFormat.RawPublicKey)));
        thirdParty!.Packages.Select(each => each.Package.Id).Should().Equal("chess", "lyrics");
        thirdParty.Packages.Should().OnlyContain(each => each.Store.Name == "Ana's store" && !each.Store.IsOfficial && each.IsUnverified && each.RunsOutOfProcess);
        appsOnly!.Packages.Select(each => each.Package.Id).Should().Equal("chess");
        official!.Store.IsOfficial.Should().BeTrue();
        official.Packages.Should().BeEmpty("the official tab holds the signed Stratos catalog only, never a third-party package");
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        after.Should().BeEmpty();
    }

    /// <summary>Verifies that only a server admin reaches the store.</summary>
    [Fact]
    public async Task Store_WithoutToken_IsUnauthorized()
    {
        // Arrange
        using var host = TestHost.Create("--Orbit:Enabled=true");
        await using var running = await host.StartAsync(cancellationToken: Cancel);

        // Act
        using var response = await running.Client.GetAsync("/api/v1/store/third-party/stores", Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private Result<SignedCatalogDto> Signed()
    {
        // The host runs on the real clock, so the catalog is dated around it.
        var now = TimeProvider.System.GetUtcNow();
        var index = new CatalogIndexDto(
            1,
            now.AddHours(-1),
            now.AddDays(7),
            [
                new CatalogEntryDto("chess", PackageKind.App, "Chess", "1.0.0", "0.0.1", "packages/chess.zip", 100, new string('a', 64), Category: "games"),
                new CatalogEntryDto("lyrics", PackageKind.Plugin, "Lyrics", "1.0.0", "0.0.1", "packages/lyrics.zip", 100, new string('b', 64), MediaType.Music),
            ]);
        var payload = JsonSerializer.SerializeToUtf8Bytes(index, StratosJson.Options);
        var publicKey = _key.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        return new SignedCatalogDto(
            Base64Url.EncodeToString(payload),
            [new CatalogSignatureDto(
                CatalogKey.IdOf(publicKey),
                Base64Url.EncodeToString(SignatureAlgorithm.Ed25519.Sign(_key, CatalogVerifier.SignedBytes(payload))),
                Base64Url.EncodeToString(publicKey))]);
    }
}
