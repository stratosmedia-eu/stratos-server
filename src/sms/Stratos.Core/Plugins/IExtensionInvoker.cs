// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Plugin.Abstractions.Extensions;

namespace Stratos.Core.Plugins;

/// <summary>
/// Calls an extension so that it cannot hurt the server: the call is limited in time, and an extension
/// that keeps failing is quarantined.
/// </summary>
public interface IExtensionInvoker
{
    /// <summary>Calls an extension and turns a timeout, an exception, or a quarantine into an error.</summary>
    /// <typeparam name="TExtension">The extension point.</typeparam>
    /// <typeparam name="TResult">What the call returns.</typeparam>
    /// <param name="extension">The extension to call.</param>
    /// <param name="operation">Makes the call. It receives a token that is canceled at the timeout.</param>
    /// <param name="cancellationToken">Token of the caller. Canceling it is not a failure of the extension.</param>
    /// <returns>
    /// The value the extension returned, or <see cref="PluginErrors.ExtensionTimedOut"/>,
    /// <see cref="PluginErrors.ExtensionFailed"/>, or <see cref="PluginErrors.ExtensionQuarantined"/>.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<TResult>> InvokeAsync<TExtension, TResult>(
        TExtension extension,
        Func<TExtension, CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default)
        where TExtension : class, IExtension;

    /// <summary>Calls an extension whose method returns a <see cref="ValueTask{TResult}"/>.</summary>
    /// <typeparam name="TExtension">The extension point.</typeparam>
    /// <typeparam name="TResult">What the call returns.</typeparam>
    /// <param name="extension">The extension to call.</param>
    /// <param name="operation">Makes the call. It receives a token that is canceled at the timeout.</param>
    /// <param name="cancellationToken">Token of the caller. Canceling it is not a failure of the extension.</param>
    /// <returns>See <see cref="InvokeAsync{TExtension, TResult}(TExtension, Func{TExtension, CancellationToken, Task{TResult}}, CancellationToken)"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<TResult>> InvokeAsync<TExtension, TResult>(
        TExtension extension,
        Func<TExtension, CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken = default)
        where TExtension : class, IExtension;
}
