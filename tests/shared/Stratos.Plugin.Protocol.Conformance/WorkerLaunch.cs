// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Protocol.Conformance;

/// <summary>How to start the worker under test: a program and its arguments. The suite adds the endpoint and the token.</summary>
/// <param name="FileName">The program, for example <c>dotnet</c> or the worker's own executable.</param>
/// <param name="Arguments">The arguments, for example the path of the worker's assembly.</param>
public sealed record WorkerLaunch(string FileName, IReadOnlyList<string> Arguments);
