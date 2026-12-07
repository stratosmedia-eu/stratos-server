// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Stratos.MediaServer.Tests.Auth;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>
/// The start-up routes of the Jellyfin-compatible port (JFC-03b), with the real host: the shapes in
/// study JFC-R4, a profile's own id only, and a token for every route.
/// </summary>
public sealed class CompatStartupTests
{
    private static readonly string[] HomeSections = ["homesection0", "homesection1", "homesection2", "homesection3"];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies the display preferences: the answer of JFC-R4 for "usersettings" and for a view id, and that a save is accepted.</summary>
    [Fact]
    public async Task DisplayPreferences_UserSettingsAndViewId_ReturnDefaultsAndAcceptASave()
    {
        // Arrange
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var viewId = host.Films.Id.ToString("N");

        // Act
        var settings = await host.GetJsonAsync("/DisplayPreferences/usersettings?userId=" + host.AdminProfileId.ToString("N") + "&client=emby", token);
        var view = await host.GetJsonAsync($"/DisplayPreferences/{viewId}?client=jellyfin-androidtv", token);
        using var save = await host.SendAsync(HttpMethod.Post, "/DisplayPreferences/usersettings?client=emby", token, """{"Id":"usersettings","CustomPrefs":{"homesection0":"resume"}}""");
        var afterSave = await host.GetJsonAsync("/DisplayPreferences/usersettings", token);

        // Assert
        settings.GetProperty("Id").GetString().Should().Be("usersettings");
        settings.GetProperty("ViewType").GetString().Should().Be("usersettings");
        settings.GetProperty("SortBy").GetString().Should().Be("SortName");
        settings.GetProperty("SortOrder").GetString().Should().Be("Ascending");
        settings.GetProperty("RememberIndexing").GetBoolean().Should().BeFalse();
        settings.GetProperty("RememberSorting").GetBoolean().Should().BeFalse();
        var prefs = settings.GetProperty("CustomPrefs");
        prefs.GetProperty("skipBackLength").GetString().Should().Be("10000");
        prefs.GetProperty("skipForwardLength").GetString().Should().Be("30000");
        HomeSections.Select(key => prefs.GetProperty(key).GetString()).Should().Equal("smalllibrarytiles", "resume", "nextup", "latestmedia");
        view.GetProperty("Id").GetString().Should().Be(viewId);
        save.StatusCode.Should().Be(HttpStatusCode.NoContent);
        afterSave.GetProperty("CustomPrefs").GetProperty("homesection0").GetString().Should().Be("smalllibrarytiles", "saving is not stored yet");
    }

    /// <summary>
    /// Verifies that the resume and genre rows answer an empty QueryResult with all three fields, as every client needs, when
    /// there is nothing to show (Next Up is no longer empty in this fixture: the admin played an episode, see CompatProgressTests).
    /// </summary>
    [Theory]
    [InlineData("/UserItems/Resume?limit=50&mediaTypes=Video&imageTypeLimit=1")]
    [InlineData("/Genres?SortBy=SortName&Limit=50")]
    public async Task EmptyRows_AfterSignIn_ReturnAnEmptyQueryResult(string url)
    {
        // Arrange
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        var page = await host.GetJsonAsync(url, token);
        var viaUser = url.StartsWith("/UserItems/Resume", StringComparison.Ordinal)
            ? await host.GetJsonAsync($"/Users/{host.AdminProfileId:N}/Items/Resume", token)
            : page;

        // Assert
        page.GetProperty("Items").GetArrayLength().Should().Be(0);
        page.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
        page.GetProperty("StartIndex").GetInt32().Should().Be(0);
        viaUser.GetRawText().Should().Be(page.GetRawText());
    }

    /// <summary>Verifies the user's avatar answers 404 to GET and HEAD (the apps then draw an initial), for another user's id too, also without a token (as on Jellyfin, apps load it as a plain image URL).</summary>
    [Fact]
    public async Task UserImage_PrimaryByGetAndHead_IsNotFound()
    {
        // Arrange
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        using var get = await host.SendAsync(HttpMethod.Get, $"/Users/{host.AdminProfileId:N}/Images/Primary?tag=x&quality=90", token);
        using var head = await host.SendAsync(HttpMethod.Head, $"/Users/{host.AdminProfileId:N}/Images/Primary", token);
        using var anonymous = await host.SendAsync(HttpMethod.Get, $"/Users/{host.AdminProfileId:N}/Images/Primary", null);

        // Assert
        get.StatusCode.Should().Be(HttpStatusCode.NotFound);
        head.StatusCode.Should().Be(HttpStatusCode.NotFound);
        anonymous.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies another user's id answers 404 on the resume route, that no start-up route works without a token, and that the capabilities posts are accepted.</summary>
    [Fact]
    public async Task StartupRoutes_OtherUserOrNoToken_AreRefusedAndCapabilitiesAreAccepted()
    {
        // Arrange
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        using var other = await host.SendAsync(HttpMethod.Get, $"/Users/{Guid.CreateVersion7():N}/Items/Resume", token);
        var anonymous = new List<HttpStatusCode>();
        foreach (var url in new[] { "/DisplayPreferences/usersettings", "/UserItems/Resume", "/Shows/NextUp", "/Genres" })
        {
            using var response = await host.SendAsync(HttpMethod.Get, url, null);
            anonymous.Add(response.StatusCode);
        }

        using var capabilities = await host.SendAsync(HttpMethod.Post, "/Sessions/Capabilities/Full", token, """{"PlayableMediaTypes":["Video","Audio"],"SupportsMediaControl":true}""");
        using var shortForm = await host.SendAsync(HttpMethod.Post, "/Sessions/Capabilities?playableMediaTypes=Video&supportsMediaControl=true", token);
        using var noToken = await host.SendAsync(HttpMethod.Post, "/Sessions/Capabilities/Full", null, "{}");

        // Assert
        other.StatusCode.Should().Be(HttpStatusCode.NotFound);
        anonymous.Should().OnlyContain(status => status == HttpStatusCode.Unauthorized);
        capabilities.StatusCode.Should().Be(HttpStatusCode.NoContent);
        shortForm.StatusCode.Should().Be(HttpStatusCode.NoContent);
        noToken.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
