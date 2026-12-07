// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Apps;
using Stratos.Sdk.Apps;

namespace Stratos.Plugin.Abstractions.Tests.Apps;

/// <summary>Tests the app manifest contract (APPS-01): what a valid manifest holds and what is refused before an install.</summary>
public sealed class AppManifestTests
{
    private static readonly AppPermissionRequest _readProgress = new("read_progress", "  Reads which films your profile has watched.  ");

    /// <summary>Verifies that a valid manifest keeps every value, with names and descriptions trimmed.</summary>
    [Fact]
    public void Create_ValidManifest_KeepsEveryValue()
    {
        // Act
        var manifest = new AppManifest("trivia", " Trivia ", "1.2.0-beta.1", AppTier.Mini, "ui/main.json", [_readProgress], [AppClient.Smp, AppClient.SmpTvWeb]);

        // Assert
        manifest.Id.Should().Be("trivia");
        manifest.Name.Should().Be("Trivia");
        manifest.Version.Should().Be("1.2.0-beta.1");
        manifest.Tier.Should().Be(AppTier.Mini);
        manifest.Entry.Should().Be("ui/main.json");
        manifest.Permissions.Should().ContainSingle().Which.Description.Should().Be("Reads which films your profile has watched.");
        manifest.Clients.Should().Equal(AppClient.Smp, AppClient.SmpTvWeb);
    }

    /// <summary>Verifies that an entry can never point outside the app's own files.</summary>
    /// <param name="entry">An entry that is not a relative path inside the app.</param>
    [Theory]
    [InlineData("")]
    [InlineData("/etc/passwd")]
    [InlineData("../server.key")]
    [InlineData("ui/../../server.key")]
    [InlineData("ui\\main.json")]
    [InlineData("C:main.json")]
    [InlineData("ui//main.json")]
    [InlineData("ui/./main.json")]
    [InlineData("ui/main.json/")]
    [InlineData("ui/ma\u0000in.json")]
    public void Create_EntryOutsideTheApp_IsRefused(string entry)
    {
        // Act
        var act = () => new AppManifest("trivia", "Trivia", "1.0.0", AppTier.Mini, entry, [], [AppClient.Smp]);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName(nameof(entry));
        AppManifest.IsValidEntry(entry).Should().BeFalse();
    }

    /// <summary>Verifies each refused value, named by the parameter that carries it.</summary>
    /// <param name="scenario">What is wrong.</param>
    /// <param name="parameter">The parameter the exception names.</param>
    [Theory]
    [InlineData("idUppercase", "id")]
    [InlineData("nameEmpty", "name")]
    [InlineData("versionNotSemver", "version")]
    [InlineData("tierUndefined", "tier")]
    [InlineData("permissionTwice", "permissions")]
    [InlineData("tooManyPermissions", "permissions")]
    [InlineData("noClient", "clients")]
    [InlineData("clientTwice", "clients")]
    [InlineData("clientUndefined", "clients")]
    public void Create_InvalidValue_IsRefused(string scenario, string parameter)
    {
        // Arrange
        var (id, name, version, tier) = ("trivia", "Trivia", "1.0.0", AppTier.Micro);
        AppPermissionRequest[] permissions = [];
        AppClient[] clients = [AppClient.Smp];
        switch (scenario)
        {
            case "idUppercase": id = "Trivia"; break;
            case "nameEmpty": name = "   "; break;
            case "versionNotSemver": version = "1.0"; break;
            case "tierUndefined": tier = (AppTier)99; break;
            case "permissionTwice": permissions = [_readProgress, _readProgress]; break;
            case "tooManyPermissions": permissions = [.. Enumerable.Range(0, AppManifest.MaxPermissions + 1).Select(n => new AppPermissionRequest($"p{n}", "Something."))]; break;
            case "noClient": clients = []; break;
            case "clientTwice": clients = [AppClient.Ssm, AppClient.Ssm]; break;
            case "clientUndefined": clients = [(AppClient)99]; break;
        }

        // Act
        var act = () => new AppManifest(id, name, version, tier, "main.json", permissions, clients);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName(parameter);
    }

    /// <summary>Verifies that a permission needs an identifier in the plugin format and a description a person can read.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="description">The description.</param>
    /// <param name="parameter">The parameter the exception names.</param>
    [Theory]
    [InlineData("Read-Progress", "Reads progress.", "id")]
    [InlineData("read_progress", " ", "description")]
    public void CreatePermission_Invalid_IsRefused(string id, string description, string parameter)
    {
        // Act
        var act = () => new AppPermissionRequest(id, description);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName(parameter);
    }

    /// <summary>
    /// Verifies that the app contract gives an app nothing to run in the server process: the apps namespace holds plain
    /// data only, no interface for app code and no type that reaches a server service.
    /// </summary>
    [Fact]
    public void AppsNamespace_PublicTypes_HoldsNoInterfaceOrService()
    {
        // Act
        var types = typeof(AppManifest).Assembly.GetExportedTypes()
            .Where(type => type.Namespace == typeof(AppManifest).Namespace)
            .ToArray();

        // Assert
        types.Should().BeEquivalentTo([typeof(AppManifest), typeof(AppPermissionRequest)]);
        types.Should().OnlyContain(type => type.IsSealed && !type.IsInterface);
    }
}
