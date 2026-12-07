// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Protocol.Conformance;

namespace Stratos.Plugin.Protocol.Tests;

/// <summary>Runs the conformance suite against the sample worker, as its own process over a real socket.</summary>
public sealed class SampleWorkerConformanceTests : WorkerConformanceContract
{
    /// <inheritdoc/>
    protected override WorkerLaunch? Launch { get; } = new(
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
        [Path.Combine(AppContext.BaseDirectory, "Stratos.Plugin.Protocol.SampleWorker.dll")]);
}
