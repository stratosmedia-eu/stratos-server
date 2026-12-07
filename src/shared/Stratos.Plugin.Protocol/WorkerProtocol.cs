// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;

namespace Stratos.Plugin.Protocol;

/// <summary>The fixed names and numbers of the out-of-process plugin protocol (docs/plugins/protocol.md).</summary>
public static partial class WorkerProtocol
{
    /// <summary>The protocol major version the <c>.proto</c> files of this package describe.</summary>
    public const uint Version = 1;

    /// <summary>
    /// The environment variable that tells a worker where to listen: <c>unix:&lt;absolute path&gt;</c> or
    /// <c>npipe:&lt;pipe name&gt;</c> (<see cref="WorkerEndpoint"/>).
    /// </summary>
    public const string EndpointVariable = "STRATOS_PLUGIN_ENDPOINT";

    /// <summary>The metadata key that carries the launch token on every call.</summary>
    public const string AuthorizationKey = "authorization";

    /// <summary>What comes before the token in <see cref="AuthorizationKey"/>.</summary>
    public const string BearerPrefix = "Bearer ";

    /// <summary>The capability of <c>MetadataProvider</c>, the mirror of <c>IMetadataProvider</c>.</summary>
    public const string MetadataProviderCapability = "stratos.metadata.provider";

    /// <summary>The capability of <c>VideoMetadataEnricher</c>, the mirror of <c>IVideoMetadataEnricher</c>.</summary>
    public const string VideoEnricherCapability = "stratos.video.enricher";

    /// <summary>
    /// The largest message a host accepts from a worker, in bytes (its gRPC channel's <c>MaxReceiveMessageSize</c>).
    /// </summary>
    public const int MaxMessageBytes = 1024 * 1024;

    /// <summary>
    /// The only variables of the host's environment a worker inherits; the host clears everything else (connection
    /// strings, API keys) before it starts a worker, then adds <see cref="EndpointVariable"/>.
    /// </summary>
    public static IReadOnlyList<string> InheritedVariables { get; } = ["PATH", "HOME", "TMPDIR", "TEMP", "TMP", "LANG", "LC_ALL", "SystemRoot", "DOTNET_ROOT"];

    /// <summary>The longest capability name, in characters.</summary>
    public const int MaxCapabilityNameLength = 100;

    /// <summary>Checks a capability name: lowercase words separated by dots, each starting with a letter.</summary>
    /// <param name="name">The name to check.</param>
    /// <returns><c>true</c> when the name is valid.</returns>
    public static bool IsValidCapabilityName(string? name) =>
        name is { Length: > 0 and <= MaxCapabilityNameLength } && CapabilityNamePattern().IsMatch(name);

    [GeneratedRegex(@"\A[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex CapabilityNamePattern();
}
