// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Apps;
using Stratos.Sdk.Store;

namespace Stratos.Core.Database.Rows;

/// <summary>An installed app with its store, as the Apps section reads it (APPS-01). See <see cref="LibraryRow"/> for why rows are shared.</summary>
public sealed class AppRow
{
    /// <summary>Gets or sets the app's identifier.</summary>
    public required string AppId { get; set; }

    /// <summary>Gets or sets the app's name.</summary>
    public required string Name { get; set; }

    /// <summary>Gets or sets the installed version.</summary>
    public required string Version { get; set; }

    /// <summary>Gets or sets the tier: <c>micro</c>, <c>mini</c> or <c>full</c>.</summary>
    public required string Tier { get; set; }

    /// <summary>Gets or sets the clients, comma-separated in camel case (<c>smp,smpTvWeb</c>).</summary>
    public required string Clients { get; set; }

    /// <summary>Gets or sets the store's identifier.</summary>
    public Guid StoreId { get; set; }

    /// <summary>Gets or sets the store's name.</summary>
    public required string StoreName { get; set; }

    /// <summary>Gets or sets a value indicating whether the store is the official one.</summary>
    public bool StoreIsOfficial { get; set; }

    /// <summary>Turns the row into the API's shape.</summary>
    /// <returns>The app.</returns>
    /// <exception cref="InvalidOperationException">Thrown when a stored tier or client is not known: the table's checks prevent it.</exception>
    public AppDto ToDto() => new(
        AppId,
        Name,
        Version,
        Parse<AppTier>(Tier),
        [.. Clients.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Parse<AppClient>)],
        new PackageStoreDto(StoreId, StoreName, StoreIsOfficial));

    /// <summary>Writes the clients as <see cref="Clients"/> holds them.</summary>
    /// <param name="clients">The clients.</param>
    /// <returns>The comma-separated text.</returns>
    public static string FormatClients(IEnumerable<AppClient> clients) =>
        string.Join(',', clients.Select(client => ToCamelCase(client.ToString())));

    private static T Parse<T>(string text)
        where T : struct, Enum =>
        Enum.TryParse<T>(text, ignoreCase: true, out var value) && Enum.IsDefined(value)
            ? value
            : throw new InvalidOperationException($"The stored value '{text}' is not a known {typeof(T).Name}.");

    private static string ToCamelCase(string name) => string.Concat(name[..1].ToLowerInvariant(), name[1..]);
}
