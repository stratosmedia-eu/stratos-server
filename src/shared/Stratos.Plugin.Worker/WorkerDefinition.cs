// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Video;

namespace Stratos.Plugin.Worker;

/// <summary>The identity and Abstractions implementations hosted by a worker process.</summary>
/// <param name="PluginId">The manifest's plugin identifier.</param>
/// <param name="PluginVersion">The manifest's plugin version.</param>
/// <param name="Providers">The worker's metadata providers.</param>
/// <param name="VideoEnrichers">Optional enrichers, run in priority order.</param>
public sealed record WorkerDefinition(string PluginId, string PluginVersion, IReadOnlyList<WorkerMetadataProvider> Providers, IReadOnlyList<IVideoMetadataEnricher>? VideoEnrichers = null);
