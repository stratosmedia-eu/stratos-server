// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Apps;

namespace Stratos.Plugin.Abstractions.Apps;

/// <summary>What an app says about itself: who it is, how big, where it starts, what it asks for, and for which clients.</summary>
/// <remarks>
/// <para>
/// An app is plain data plus its own files. It never runs in the server process: this package gives an app no
/// interface to implement and no server service to call, so there is nothing the server could load in-process. A
/// client runs it sandboxed (micro apps as a UI schema, the others in a sandbox the client provides), and anything an
/// app may do goes through its <see cref="Permissions"/>.
/// </para>
/// <para>
/// The store an app comes from is not part of the manifest: the manifest is written by the app's author, the store of
/// origin is recorded by the server when it installs the app (DECISIONS.md D-05), so a manifest copied into another
/// store cannot claim to come from the first.
/// </para>
/// </remarks>
public sealed record AppManifest
{
    /// <summary>The maximum length of the entry path, in characters.</summary>
    public const int MaxEntryLength = 200;

    /// <summary>The maximum number of permissions one app asks for.</summary>
    public const int MaxPermissions = 32;

    /// <summary>Initializes a new instance of the <see cref="AppManifest"/> class.</summary>
    /// <param name="id">The permanent identifier, in the format of a plugin identifier (<see cref="PluginDescriptor"/>).</param>
    /// <param name="name">The name shown to people. Surrounding white space is removed.</param>
    /// <param name="version">The app's version, Semantic Versioning 2.0.0.</param>
    /// <param name="tier">How big the app is.</param>
    /// <param name="entry">
    /// Where the app starts: a path inside the app's own files, relative, with <c>/</c> between folders (for example
    /// <c>ui/main.json</c>). No <c>..</c>, no leading <c>/</c>, no <c>\</c> and no <c>:</c>, so it can never point
    /// outside the app.
    /// </param>
    /// <param name="permissions">What the app asks to be allowed; empty for an app that needs nothing.</param>
    /// <param name="clients">The clients the app is made for; at least one.</param>
    /// <exception cref="ArgumentException">
    /// Thrown when a value is not valid: a wrong manifest is refused before anything is installed.
    /// </exception>
    public AppManifest(
        string id,
        string name,
        string version,
        AppTier tier,
        string entry,
        IReadOnlyCollection<AppPermissionRequest> permissions,
        IReadOnlyCollection<AppClient> clients)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(permissions);
        ArgumentNullException.ThrowIfNull(clients);
        if (!PluginDescriptor.IsValidId(id))
        {
            throw new ArgumentException("An app identifier has the format of a plugin identifier.", nameof(id));
        }

        var displayName = name.Trim();
        if (displayName.Length is 0 or > PluginDescriptor.MaxDisplayNameLength)
        {
            throw new ArgumentException($"An app name has 1 to {PluginDescriptor.MaxDisplayNameLength} characters.", nameof(name));
        }

        if (!PluginDescriptor.IsValidVersion(version))
        {
            throw new ArgumentException("An app version follows Semantic Versioning 2.0.0, for example 1.4.0.", nameof(version));
        }

        if (!Enum.IsDefined(tier))
        {
            throw new ArgumentException("The tier is not a defined value.", nameof(tier));
        }

        if (!IsValidEntry(entry))
        {
            throw new ArgumentException("The entry is a relative path inside the app: no '..', no leading '/', no '\\' and no ':'.", nameof(entry));
        }

        if (permissions.Count > MaxPermissions || permissions.Any(permission => permission is null)
            || permissions.Select(permission => permission.Id).Distinct(StringComparer.Ordinal).Count() != permissions.Count)
        {
            throw new ArgumentException($"An app asks for at most {MaxPermissions} permissions, each once.", nameof(permissions));
        }

        if (clients.Count == 0 || clients.Any(client => !Enum.IsDefined(client)) || clients.Distinct().Count() != clients.Count)
        {
            throw new ArgumentException("An app names at least one client, each a defined value and each once.", nameof(clients));
        }

        Id = id;
        Name = displayName;
        Version = version;
        Tier = tier;
        Entry = entry;
        Permissions = [.. permissions];
        Clients = [.. clients];
    }

    /// <summary>Gets the app's permanent identifier.</summary>
    public string Id { get; }

    /// <summary>Gets the name shown to people.</summary>
    public string Name { get; }

    /// <summary>Gets the app's version.</summary>
    public string Version { get; }

    /// <summary>Gets how big the app is.</summary>
    public AppTier Tier { get; }

    /// <summary>Gets where the app starts, relative to its own files.</summary>
    public string Entry { get; }

    /// <summary>Gets what the app asks to be allowed.</summary>
    public IReadOnlyList<AppPermissionRequest> Permissions { get; }

    /// <summary>Gets the clients the app is made for.</summary>
    public IReadOnlyList<AppClient> Clients { get; }

    /// <summary>Checks an entry path: relative, inside the app, at most <see cref="MaxEntryLength"/> characters.</summary>
    /// <param name="entry">The path to check.</param>
    /// <returns><c>true</c> when the path is a valid entry.</returns>
    public static bool IsValidEntry(string? entry) =>
        entry is { Length: > 0 and <= MaxEntryLength }
        && !entry.StartsWith('/')
        && !entry.Contains('\\', StringComparison.Ordinal)
        && !entry.Contains(':', StringComparison.Ordinal)
        && entry.Split('/').All(segment => segment.Length > 0 && segment != "." && segment != ".." && !segment.Any(char.IsControl));
}
