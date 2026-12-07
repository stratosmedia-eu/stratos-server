// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Extensions;

namespace Stratos.Core.Tests.Plugins;

/// <summary>An extension whose behavior a test writes, and that counts how often it was called.</summary>
internal class ScriptedExtension(Func<CancellationToken, Task<string>> behavior) : IExtension
{
    private int _calls;

    /// <summary>Gets how many times <see cref="RunAsync"/> ran.</summary>
    public int Calls => Volatile.Read(ref _calls);

    /// <summary>Creates an extension that always answers <c>ok</c>.</summary>
    /// <returns>The extension.</returns>
    public static ScriptedExtension Healthy() => new(_ => Task.FromResult("ok"));

    /// <summary>Creates an extension that always throws.</summary>
    /// <param name="message">The exception message.</param>
    /// <returns>The extension.</returns>
    public static ScriptedExtension Failing(string message = "boom") =>
        new(_ => Task.FromException<string>(new InvalidOperationException(message)));

    /// <summary>Runs the scripted behavior.</summary>
    /// <param name="cancellationToken">The token the invoker passes.</param>
    /// <returns>What the script returns.</returns>
    public Task<string> RunAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        return behavior(cancellationToken);
    }
}
