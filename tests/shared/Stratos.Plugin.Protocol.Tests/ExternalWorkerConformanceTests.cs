// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Protocol.Conformance;

namespace Stratos.Plugin.Protocol.Tests;

/// <summary>
/// Runs the conformance suite against any worker, in any language: <c>STRATOS_CONFORMANCE_WORKER</c> names its program,
/// <c>STRATOS_CONFORMANCE_WORKER_ARGS</c> optionally its arguments (separated by spaces). Skipped when unset.
/// </summary>
public sealed class ExternalWorkerConformanceTests : WorkerConformanceContract
{
    /// <summary>The variable that names the worker's program.</summary>
    public const string ProgramVariable = "STRATOS_CONFORMANCE_WORKER";

    /// <summary>The variable that holds the worker's arguments.</summary>
    public const string ArgumentsVariable = "STRATOS_CONFORMANCE_WORKER_ARGS";

    /// <inheritdoc/>
    protected override WorkerLaunch? Launch { get; } = Environment.GetEnvironmentVariable(ProgramVariable) is { Length: > 0 } program
        ? new(program, (Environment.GetEnvironmentVariable(ArgumentsVariable) ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        : null;

    /// <inheritdoc/>
    protected override string SkipReason => $"{ProgramVariable} is not set: no external worker to test.";
}
