// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.Mail;
using System.Text.Json;

namespace Stratos.Plugin.Abstractions.Manifests;

/// <summary>
/// What an external plugin's package says about it beyond its <see cref="PluginDescriptor"/> (OOP-01): where it runs,
/// the oldest server it works with, who maintains it, and its settings.
/// </summary>
/// <remarks>
/// <para>
/// The worker answers the handshake with the same identifier and version as <see cref="Descriptor"/>; a host stops a
/// worker that does not. The capabilities are not part of the manifest: the worker declares them in the handshake.
/// </para>
/// <para>
/// The store a plugin came from is not part of it either: the server records that at install (DECISIONS.md D-05).
/// </para>
/// </remarks>
public sealed record PluginManifest
{
    /// <summary>The maximum length of the maintainer contact, in characters.</summary>
    public const int MaxContactLength = 200;

    /// <summary>The largest settings schema, as JSON text, in characters.</summary>
    public const int MaxSettingsSchemaLength = 64 * 1024;

    /// <summary>Initializes a new instance of the <see cref="PluginManifest"/> class.</summary>
    /// <param name="descriptor">Who the plugin is: identifier, name, version, kind, media type.</param>
    /// <param name="runsOn">Where the plugin runs; at least one role.</param>
    /// <param name="minHostVersion">
    /// The oldest server version the plugin works with, Semantic Versioning 2.0.0. The server sends each worker the
    /// newest version of the plugin whose minimum it meets.
    /// </param>
    /// <param name="maintainerContact">
    /// An e-mail address or an <c>https</c> URL where breaking-change notices reach the maintainer (DECISIONS.md D-18).
    /// </param>
    /// <param name="settingsSchema">
    /// The plugin's settings as the language-neutral JSON settings schema (D-17): a JSON object, or <c>null</c> for a
    /// plugin without settings. SSM renders it and the server checks the values against it.
    /// </param>
    /// <param name="price">Reserved for paid plugins; must be <c>null</c> in v1.</param>
    /// <exception cref="ArgumentException">Thrown when a value is not valid, or a price is given.</exception>
    public PluginManifest(
        PluginDescriptor descriptor,
        PluginRunsOn runsOn,
        string minHostVersion,
        string maintainerContact,
        JsonElement? settingsSchema = null,
        PluginPrice? price = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (runsOn == PluginRunsOn.None || (runsOn & ~(PluginRunsOn.Server | PluginRunsOn.Worker)) != 0)
        {
            throw new ArgumentException("A plugin runs on the server, on workers, or both.", nameof(runsOn));
        }

        if (!PluginDescriptor.IsValidVersion(minHostVersion))
        {
            throw new ArgumentException("The minimum host version follows Semantic Versioning 2.0.0.", nameof(minHostVersion));
        }

        if (!IsValidContact(maintainerContact))
        {
            throw new ArgumentException($"The maintainer contact is an e-mail address or an https URL, at most {MaxContactLength} characters.", nameof(maintainerContact));
        }

        if (settingsSchema is { } schema && (schema.ValueKind != JsonValueKind.Object || schema.GetRawText().Length > MaxSettingsSchemaLength))
        {
            throw new ArgumentException($"The settings schema is a JSON object of at most {MaxSettingsSchemaLength} characters.", nameof(settingsSchema));
        }

        if (price is not null)
        {
            throw new ArgumentException("Every plugin is free in v1; the price field is reserved (DECISIONS.md D-05).", nameof(price));
        }

        Descriptor = descriptor;
        RunsOn = runsOn;
        MinHostVersion = minHostVersion;
        MaintainerContact = maintainerContact;
        SettingsSchema = settingsSchema?.Clone();
        Price = price;
    }

    /// <summary>Gets who the plugin is.</summary>
    public PluginDescriptor Descriptor { get; }

    /// <summary>Gets where the plugin runs.</summary>
    public PluginRunsOn RunsOn { get; }

    /// <summary>Gets the oldest server version the plugin works with.</summary>
    public string MinHostVersion { get; }

    /// <summary>Gets where breaking-change notices reach the maintainer.</summary>
    public string MaintainerContact { get; }

    /// <summary>Gets the settings schema, or <c>null</c> for a plugin without settings.</summary>
    public JsonElement? SettingsSchema { get; }

    /// <summary>Gets the price; always <c>null</c> in v1.</summary>
    public PluginPrice? Price { get; }

    /// <summary>Checks a maintainer contact: an e-mail address or an absolute <c>https</c> URL without user name or password.</summary>
    /// <param name="contact">The contact to check.</param>
    /// <returns><c>true</c> when the contact is valid.</returns>
    public static bool IsValidContact(string? contact) =>
        contact is { Length: > 0 and <= MaxContactLength }
        && contact.Trim() == contact
        && ((Uri.TryCreate(contact, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Length > 0 && uri.UserInfo.Length == 0)
            || (!contact.Contains("://", StringComparison.Ordinal) && MailAddress.TryCreate(contact, out var mail) && mail.Address == contact));
}
