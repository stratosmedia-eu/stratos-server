// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Protocol.V1;

namespace Stratos.Plugin.Protocol;

/// <summary>The negotiation rules of the handshake, the same for every host and every worker written in .NET.</summary>
public static class Handshakes
{
    /// <summary>
    /// Answers a host's handshake for a worker: the newest protocol version both speak, and for each capability the
    /// worker implements, the newest version the host offered.
    /// </summary>
    /// <param name="request">The host's offer.</param>
    /// <param name="pluginId">The plugin's identifier, as in its manifest.</param>
    /// <param name="pluginVersion">The plugin's version, as in its manifest.</param>
    /// <param name="protocolVersions">The protocol versions the worker speaks.</param>
    /// <param name="implemented">The capabilities the worker implements, any number of versions per name.</param>
    /// <returns>The answer, or <c>null</c> when the two share no protocol version.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <c>null</c>.</exception>
    public static HandshakeResponse? Answer(
        HandshakeRequest request,
        string pluginId,
        string pluginVersion,
        IReadOnlyCollection<uint> protocolVersions,
        IReadOnlyCollection<Capability> implemented)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(protocolVersions);
        ArgumentNullException.ThrowIfNull(implemented);

        var common = request.ProtocolVersions.Intersect(protocolVersions).ToArray();
        if (common.Length == 0)
        {
            return null;
        }

        var agreed = request.Offered
            .Where(offer => implemented.Any(own => own.Name == offer.Name && own.Version == offer.Version))
            .GroupBy(offer => offer.Name, StringComparer.Ordinal)
            .Select(group => new Capability { Name = group.Key, Version = group.Max(offer => offer.Version) })
            .OrderBy(capability => capability.Name, StringComparer.Ordinal);

        var response = new HandshakeResponse { ProtocolVersion = common.Max(), PluginId = pluginId, PluginVersion = pluginVersion };
        response.Capabilities.AddRange(agreed);
        return response;
    }

    /// <summary>
    /// Checks a worker's answer against what the host offered: one of the offered versions, a valid plugin identifier
    /// and version, and only offered capabilities, each name once. The host stops a worker whose answer breaks a rule.
    /// </summary>
    /// <param name="request">What the host offered.</param>
    /// <param name="response">What the worker answered.</param>
    /// <returns><c>null</c> when the answer keeps the rules, else the first rule it breaks.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <c>null</c>.</exception>
    public static string? Check(HandshakeRequest request, HandshakeResponse response)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(response);

        if (!request.ProtocolVersions.Contains(response.ProtocolVersion))
        {
            return $"protocol version {response.ProtocolVersion} was not offered";
        }

        if (!PluginDescriptor.IsValidId(response.PluginId))
        {
            return "the plugin identifier is not valid";
        }

        if (!PluginDescriptor.IsValidVersion(response.PluginVersion))
        {
            return "the plugin version is not Semantic Versioning 2.0.0";
        }

        if (response.Capabilities.Select(capability => capability.Name).Distinct(StringComparer.Ordinal).Count() != response.Capabilities.Count)
        {
            return "a capability is named twice";
        }

        // By name and version only: a later protocol may add fields to Capability, and an echo must still match.
        var foreign = response.Capabilities.FirstOrDefault(capability => !WorkerProtocol.IsValidCapabilityName(capability.Name)
            || !request.Offered.Any(offer => offer.Name == capability.Name && offer.Version == capability.Version));
        return foreign is null ? null : $"capability {foreign.Name} version {foreign.Version} was not offered";
    }

    /// <summary>
    /// Checks a worker's answer as <see cref="Check(HandshakeRequest, HandshakeResponse)"/> does, and that the worker is
    /// the plugin that was installed: the identifier and version of its manifest. A host always uses this one.
    /// </summary>
    /// <param name="request">What the host offered.</param>
    /// <param name="response">What the worker answered.</param>
    /// <param name="expectedId">The plugin identifier of the installed package's manifest.</param>
    /// <param name="expectedVersion">The version of the installed package's manifest.</param>
    /// <returns><c>null</c> when the answer keeps the rules, else the first rule it breaks.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <c>null</c>.</exception>
    public static string? Check(HandshakeRequest request, HandshakeResponse response, string expectedId, string expectedVersion)
    {
        ArgumentNullException.ThrowIfNull(expectedId);
        ArgumentNullException.ThrowIfNull(expectedVersion);
        return Check(request, response)
            ?? (response.PluginId != expectedId || response.PluginVersion != expectedVersion
                ? $"the worker says it is {response.PluginId} {response.PluginVersion}, not the installed {expectedId} {expectedVersion}"
                : null);
    }
}
