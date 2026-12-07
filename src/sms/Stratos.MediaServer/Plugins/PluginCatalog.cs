// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;

namespace Stratos.MediaServer.Plugins;

/// <summary>
/// The plugins of this server with the state each one has until the next restart (D-03: enabling,
/// disabling, or replacing a plugin takes a restart).
/// </summary>
internal sealed class PluginCatalog
{
    /// <summary>The configuration section that holds one child section per plugin.</summary>
    public const string SectionName = "Plugins";

    /// <summary>
    /// The key in a plugin's section that switches the plugin on or off. A missing value means the plugin's own default
    /// (<see cref="PluginDescriptor.EnabledByDefault"/>): on for most, off for the ones a server turns on deliberately.
    /// </summary>
    public const string EnabledKey = "Enabled";

    /// <summary>
    /// The key in a media type's section (<c>Plugins:Video:Provider</c>) that names the plugin acting as the
    /// domain provider of that media type.
    /// </summary>
    public const string ProviderKey = "Provider";

    private PluginCatalog(IReadOnlyList<PluginRegistration> plugins) => Plugins = plugins;

    /// <summary>Gets every plugin of this server, ordered by identifier.</summary>
    public IReadOnlyList<PluginRegistration> Plugins { get; }

    /// <summary>Decides the state of every plugin from the configuration.</summary>
    /// <param name="plugins">The plugins compiled into this server.</param>
    /// <param name="pluginsSection">The <c>Plugins</c> configuration section.</param>
    /// <returns>The catalog.</returns>
    /// <exception cref="PluginConfigurationException">
    /// Thrown when two plugins share an identifier, a value cannot be read, a selected domain provider does not
    /// exist or is disabled, or a media type is left with more than one enabled domain provider.
    /// </exception>
    public static PluginCatalog Create(IReadOnlyList<IStratosPlugin> plugins, IConfiguration pluginsSection)
    {
        ArgumentNullException.ThrowIfNull(plugins);
        ArgumentNullException.ThrowIfNull(pluginsSection);

        var known = plugins
            .Select(plugin => (Plugin: plugin, plugin.Descriptor))
            .OrderBy(entry => entry.Descriptor.Id, StringComparer.Ordinal)
            .ToArray();
        if (known.GroupBy(entry => entry.Descriptor.Id, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1) is { } duplicate)
        {
            throw new PluginConfigurationException($"Two plugins have the identifier '{duplicate.Key}'. Plugin identifiers are unique.");
        }

        var states = known.ToDictionary(
            entry => entry.Descriptor.Id,
            entry => IsEnabled(pluginsSection, entry.Descriptor.Id, entry.Descriptor.EnabledByDefault) ? PluginState.Enabled : PluginState.Disabled,
            StringComparer.Ordinal);

        foreach (var mediaType in Enum.GetValues<MediaType>())
        {
            var providers = known
                .Where(entry => entry.Descriptor.Kind == PluginKind.DomainProvider && entry.Descriptor.MediaType == mediaType)
                .Select(entry => entry.Descriptor.Id)
                .ToArray();
            SelectDomainProvider(pluginsSection, mediaType, providers, states);
        }

        return new PluginCatalog([.. known.Select(entry => new PluginRegistration(entry.Plugin, entry.Descriptor, states[entry.Descriptor.Id]))]);
    }

    private static bool IsEnabled(IConfiguration pluginsSection, string pluginId, bool enabledByDefault)
    {
        var key = $"{pluginId}:{EnabledKey}";
        var value = pluginsSection[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            return enabledByDefault;
        }

        return bool.TryParse(value.Trim(), out var enabled)
            ? enabled
            : throw new PluginConfigurationException($"{SectionName}:{key} must be true or false, but is '{value}'.");
    }

    /// <summary>Leaves at most one enabled domain provider for <paramref name="mediaType"/>; the others become replaced.</summary>
    private static void SelectDomainProvider(
        IConfiguration pluginsSection,
        MediaType mediaType,
        string[] providers,
        Dictionary<string, PluginState> states)
    {
        var key = $"{SectionName}:{mediaType}:{ProviderKey}";
        var enabled = providers.Where(id => states[id] == PluginState.Enabled).ToArray();
        var selected = pluginsSection[$"{mediaType}:{ProviderKey}"]?.Trim();
        if (string.IsNullOrEmpty(selected))
        {
            if (enabled.Length > 1)
            {
                throw new PluginConfigurationException(
                    $"More than one enabled plugin is a domain provider for {mediaType}: {string.Join(", ", enabled)}. Set {key} to the one to use.");
            }

            return;
        }

        if (!providers.Contains(selected, StringComparer.Ordinal))
        {
            var available = providers.Length == 0 ? "none" : string.Join(", ", providers);
            throw new PluginConfigurationException(
                $"{key} is '{selected}', which is not a domain provider for {mediaType} on this server (available: {available}).");
        }

        if (states[selected] != PluginState.Enabled)
        {
            throw new PluginConfigurationException(
                $"{key} selects the plugin '{selected}', which is disabled. Enable it or select another domain provider.");
        }

        foreach (var other in enabled.Where(id => !string.Equals(id, selected, StringComparison.Ordinal)))
        {
            states[other] = PluginState.Replaced;
        }
    }
}
