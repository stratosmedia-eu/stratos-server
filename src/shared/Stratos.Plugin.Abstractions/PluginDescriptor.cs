// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Abstractions;

/// <summary>
/// What a plugin says about itself: who it is, which version, and what it is to the server.
/// </summary>
/// <remarks>
/// <para>
/// A descriptor is plain data, so the same shape describes a built-in plugin (compiled into the server)
/// and an external one (out-of-process, described by its manifest; DECISIONS.md D-03).
/// </para>
/// <para>
/// <b>Identifier format.</b> Lowercase ASCII letters, digits, and underscores, starting with a letter, at
/// most <see cref="MaxIdLength"/> characters: <c>video</c>, <c>jellyfin_compat</c>. The identifier is
/// permanent. It appears in configuration keys (<c>Plugins:&lt;id&gt;:Enabled</c>) and in the names of
/// the plugin's database tables (<see cref="Migrations.PluginMigrations"/>), which is why the format is this narrow.
/// </para>
/// <para>
/// <b>Version format.</b> Semantic Versioning 2.0.0: <c>1.4.0</c>, <c>2.0.0-beta.1</c>, <c>1.0.0+build.7</c>.
/// </para>
/// </remarks>
public sealed partial record PluginDescriptor
{
    /// <summary>The maximum length of a plugin identifier, in characters.</summary>
    public const int MaxIdLength = 40;

    /// <summary>The maximum length of a display name, in characters.</summary>
    public const int MaxDisplayNameLength = 100;

    /// <summary>The maximum length of a version string, in characters.</summary>
    public const int MaxVersionLength = 64;

    /// <summary>Initializes a new instance of the <see cref="PluginDescriptor"/> class.</summary>
    /// <param name="id">The permanent identifier, in the format described in the remarks of this type.</param>
    /// <param name="displayName">The name shown to the server admin. Surrounding white space is removed.</param>
    /// <param name="version">The plugin's version, Semantic Versioning 2.0.0.</param>
    /// <param name="kind">What the plugin is to the server.</param>
    /// <param name="mediaType">
    /// The media type the plugin owns (required for <see cref="PluginKind.DomainProvider"/>) or adds to
    /// (optional for <see cref="PluginKind.Extension"/>; <c>null</c> for a plugin that is not about one media type).
    /// </param>
    /// <exception cref="ArgumentException">
    /// Thrown when the identifier, name, or version is not valid, an enum value is not defined, or a
    /// domain provider names no media type. A wrong descriptor is a bug in the plugin, not a runtime condition.
    /// </exception>
    public PluginDescriptor(string id, string displayName, string version, PluginKind kind, MediaType? mediaType = null)
    {
        ArgumentNullException.ThrowIfNull(displayName);
        if (!IsValidId(id))
        {
            throw new ArgumentException(
                $"A plugin identifier is lowercase ASCII letters, digits, and underscores, starting with a letter, at most {MaxIdLength} characters.",
                nameof(id));
        }

        var name = displayName.Trim();
        if (name.Length is 0 or > MaxDisplayNameLength)
        {
            throw new ArgumentException($"A plugin display name has 1 to {MaxDisplayNameLength} characters.", nameof(displayName));
        }

        if (!IsValidVersion(version))
        {
            throw new ArgumentException("A plugin version follows Semantic Versioning 2.0.0, for example 1.4.0 or 2.0.0-beta.1.", nameof(version));
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentException("The plugin kind is not a defined value.", nameof(kind));
        }

        if (mediaType is { } target && !Enum.IsDefined(target))
        {
            throw new ArgumentException("The media type is not a defined value.", nameof(mediaType));
        }

        if (kind == PluginKind.DomainProvider && mediaType is null)
        {
            throw new ArgumentException("A domain provider names the media type it owns.", nameof(mediaType));
        }

        Id = id;
        DisplayName = name;
        Version = version;
        Kind = kind;
        MediaType = mediaType;
    }

    /// <summary>Gets the permanent identifier of the plugin.</summary>
    public string Id { get; }

    /// <summary>Gets the name shown to the server admin.</summary>
    public string DisplayName { get; }

    /// <summary>Gets the plugin's version, Semantic Versioning 2.0.0.</summary>
    public string Version { get; }

    /// <summary>Gets what the plugin is to the server.</summary>
    public PluginKind Kind { get; }

    /// <summary>
    /// Gets the media type the plugin owns (domain provider) or adds to (extension), or <c>null</c> for an
    /// extension that is not about one media type.
    /// </summary>
    public MediaType? MediaType { get; }

    /// <summary>
    /// Gets a value indicating whether the plugin is on when the server's configuration says nothing about it
    /// (<c>Plugins:&lt;id&gt;:Enabled</c> missing). <c>true</c> unless the plugin is for something a server turns on
    /// deliberately, such as a media type after v1 (photos) or a feature v1 deployments ship without.
    /// </summary>
    public bool EnabledByDefault { get; init; } = true;

    /// <summary>Tells whether a string is a valid plugin identifier.</summary>
    /// <param name="id">The candidate identifier.</param>
    /// <returns><c>true</c> when <paramref name="id"/> has the format described in the remarks of this type.</returns>
    public static bool IsValidId(string? id) => id is not null && IdPattern().IsMatch(id);

    /// <summary>Tells whether a string is a valid plugin version.</summary>
    /// <param name="version">The candidate version.</param>
    /// <returns><c>true</c> when <paramref name="version"/> follows Semantic Versioning 2.0.0.</returns>
    public static bool IsValidVersion(string? version) =>
        version is { Length: > 0 and <= MaxVersionLength } && VersionPattern().IsMatch(version);

    [GeneratedRegex(@"^[a-z][a-z0-9_]{0,39}\z")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?(\+[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?\z")]
    private static partial Regex VersionPattern();
}
