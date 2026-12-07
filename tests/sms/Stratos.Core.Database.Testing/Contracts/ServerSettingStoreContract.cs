// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Server;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>The behaviour <see cref="IServerSettingStore"/> must have on every provider (ADMNET-01d).</summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class ServerSettingStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _now = new(2026, 10, 23, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a setting never written reads as missing, and a written one reads back with its last value.</summary>
    [Fact]
    public async Task SetAsync_WrittenTwice_ReadsTheLastValue()
    {
        // Arrange
        var store = await GetAsync<IServerSettingStore>();
        var key = "test." + Guid.CreateVersion7().ToString("N");

        // Act
        var before = await store.GetAsync(key, Cancel);
        await store.SetAsync(new ServerSetting(key, "false"), _now, Cancel);
        await store.SetAsync(new ServerSetting(key, "true"), _now.AddMinutes(1), Cancel);
        var after = await store.GetAsync(key, Cancel);

        // Assert
        before.Should().BeNull();
        after.Should().Be(new ServerSetting(key, "true"));
    }
}
