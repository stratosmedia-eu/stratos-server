// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Ids;
using Stratos.Core.Results;
using Stratos.Core.Store;
using Stratos.Sdk.Store;

namespace Stratos.Core.Tests.Store;

/// <summary>Tests adding a third-party store by URL (ORB-03): the warning, the address, the signed catalog, the trusted keys.</summary>
public sealed class AddThirdPartyStoreHandlerTests
{
    private const string Url = "https://store.example.test/catalog.json";
    private readonly IPackageStoreRepository _stores = Substitute.For<IPackageStoreRepository>();
    private readonly IStoreCatalogSource _source = Substitute.For<IStoreCatalogSource>();
    private readonly byte[] _key = FakeSignatures.NewKey();

    /// <summary>Initializes a new instance of the <see cref="AddThirdPartyStoreHandlerTests"/> class.</summary>
    public AddThirdPartyStoreHandlerTests() =>
        _stores.AddThirdPartyAsync(Arg.Any<ThirdPartyStore>(), Arg.Any<CancellationToken>()).Returns(Result.Success());

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that an accepted warning and a signed catalog add the store with the keys that signed it, named after its host.</summary>
    [Fact]
    public async Task HandleAsync_SignedCatalog_AddsTheStoreWithItsKeys()
    {
        // Arrange
        Serve(FakeSignatures.SignedCatalog(Index(), _key));

        // Act
        var added = await Handler().HandleAsync(new AddThirdPartyStoreRequest(Url, AcceptUnverified: true), Cancel);

        // Assert
        added.IsSuccess.Should().BeTrue();
        added.Value.Name.Should().Be("store.example.test");
        added.Value.Keys.Should().ContainSingle().Which.KeyId.Should().Be(CatalogKey.IdOf(_key));
        await _stores.Received(1).AddThirdPartyAsync(added.Value, Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies each refusal, and that nothing is fetched before the warning is accepted and the address is valid.</summary>
    /// <param name="scenario">What is wrong.</param>
    /// <param name="code">The expected error code.</param>
    [Theory]
    [InlineData("warningNotAccepted", "store.warningNotAccepted")]
    [InlineData("plainHttp", "store.urlInvalid")]
    [InlineData("userInfo", "store.urlInvalid")]
    [InlineData("nameWithControl", "store.nameInvalid")]
    [InlineData("unsigned", "store.catalogSignatureInvalid")]
    [InlineData("keyNotMatchingItsId", "store.catalogSignatureInvalid")]
    [InlineData("unreachable", "store.unreachable")]
    public async Task HandleAsync_Invalid_IsRefused(string scenario, string code)
    {
        // Arrange
        var signed = FakeSignatures.SignedCatalog(Index(), _key);
        var request = new AddThirdPartyStoreRequest(Url, AcceptUnverified: true);
        switch (scenario)
        {
            case "warningNotAccepted": request = request with { AcceptUnverified = false }; break;
            case "plainHttp": request = request with { Url = "http://store.example.test/catalog.json" }; break;
            case "userInfo": request = request with { Url = "https://me:secret@store.example.test/catalog.json" }; break;
            case "nameWithControl": request = request with { Name = "Ana\u0007" }; break;
            case "unsigned": signed = signed with { Signatures = [signed.Signatures[0] with { PublicKey = null }] }; break;
            case "keyNotMatchingItsId": signed = signed with { Signatures = [signed.Signatures[0] with { KeyId = "0000000000000000" }] }; break;
        }

        if (scenario == "unreachable")
        {
            _source.FetchAsync(Arg.Any<Uri>(), Arg.Any<CancellationToken>()).Returns(StoreErrors.StoreUnreachable);
        }
        else
        {
            Serve(signed);
        }

        // Act
        var added = await Handler().HandleAsync(request, Cancel);

        // Assert
        added.Error.Code.Should().Be(code);
        await _stores.DidNotReceive().AddThirdPartyAsync(Arg.Any<ThirdPartyStore>(), Arg.Any<CancellationToken>());
        if (scenario is "warningNotAccepted" or "plainHttp" or "userInfo")
        {
            await _source.DidNotReceive().FetchAsync(Arg.Any<Uri>(), Arg.Any<CancellationToken>());
        }
    }

    private AddThirdPartyStoreHandler Handler() =>
        new(_stores, _source, new CatalogVerifier(new FakeSignatures(), new FixedTimeProvider(Samples.Now)), new UuidV7Generator(TimeProvider.System), new FixedTimeProvider(Samples.Now));

    private void Serve(SignedCatalogDto catalog) =>
        _source.FetchAsync(Arg.Any<Uri>(), Arg.Any<CancellationToken>()).Returns(catalog);

    private static CatalogIndexDto Index() => new(
        1,
        Samples.Now.AddHours(-1),
        Samples.Now.AddDays(7),
        [new CatalogEntryDto("chess", PackageKind.App, "Chess", "1.0.0", "1.0.0", "packages/chess.zip", 100, new string('a', 64))]);
}
