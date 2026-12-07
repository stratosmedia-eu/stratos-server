// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.People;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Items;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>The cast of an item in the Jellyfin apps (VID-07), through the compat port: <c>People</c> on the item's own page.</summary>
public sealed class CompatPeopleTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-compat-people-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies the <c>People</c> list: name, role, Jellyfin's type names, and a stable identifier per person.</summary>
    [Fact]
    public async Task Item_WithPeople_ListsThemLikeJellyfin()
    {
        // Arrange
        await using var world = await CompatPlaybackTests.CompatWorld.StartAsync(_folder);
        Directory.CreateDirectory(Path.Combine(_folder, "Eps"));
        await File.WriteAllBytesAsync(Path.Combine(_folder, "Eps", "Eps.mkv"), [0, 0, 0, 0], Cancel);
        var item = await world.Streams.AddLocalItemAsync("Eps", "Eps/Eps.mkv");
        await world.Streams.Services.GetRequiredService<IItemPeopleStore>().ReplaceAsync(
            item.Id,
            [
                new ItemPerson(item.Id, 0, PersonKind.Actor, "Amy Example", "Louise", 77, null),
                new ItemPerson(item.Id, 1, PersonKind.Director, "Denis Example", null, null, null),
                new ItemPerson(item.Id, 2, PersonKind.Writer, "Eric Example", "Screenplay", 79, null),
            ],
            Cancel);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        using var response = await world.SendAsync(HttpMethod.Get, $"/Items/{item.Id:N}", token);
        using var again = await world.SendAsync(HttpMethod.Get, $"/Items/{item.Id:N}", token);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
        using var second = JsonDocument.Parse(await again.Content.ReadAsStringAsync(Cancel));

        // Assert
        var people = document.RootElement.GetProperty("People").EnumerateArray().ToArray();
        people.Select(person => (person.GetProperty("Name").GetString(), person.GetProperty("Type").GetString())).Should().Equal(
            ("Amy Example", "Actor"), ("Denis Example", "Director"), ("Eric Example", "Writer"));
        people[0].GetProperty("Role").GetString().Should().Be("Louise");
        people[1].TryGetProperty("Role", out _).Should().BeFalse();
        people.Select(person => person.GetProperty("Id").GetString()).Distinct().Should().HaveCount(3);
        second.RootElement.GetProperty("People")[0].GetProperty("Id").GetString().Should().Be(people[0].GetProperty("Id").GetString());
    }
}
