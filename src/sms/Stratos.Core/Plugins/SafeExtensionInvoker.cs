// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using Stratos.Core.Results;
using Stratos.Plugin.Abstractions.Extensions;
using static Stratos.Core.Plugins.ExtensionCircuit;

namespace Stratos.Core.Plugins;

/// <summary>
/// Calls extensions with a per-call timeout and a circuit breaker per extension type, and reports which
/// extensions are quarantined.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it guarantees.</b> The caller gets an answer within <see cref="ExtensionInvokerOptions.CallTimeout"/>
/// whatever the extension does, and an extension that fails <see cref="ExtensionInvokerOptions.FailureThreshold"/>
/// times in a row is not called for <see cref="ExtensionInvokerOptions.CoolDown"/>. Then one trial call is let
/// through: its success lets the extension back in, its failure starts a new cool-down. Extension calls
/// run on the thread pool, so an extension that blocks its thread cannot block the caller.
/// </para>
/// <para>
/// <b>What it cannot do.</b> A call that ignores its token keeps running after the timeout; its result is
/// discarded. Out-of-memory, stack overflow, and exit calls are not caught. Only a process boundary stops
/// those (DECISIONS.md D-03), so this class is the in-process safety net for built-in plugins, not isolation.
/// </para>
/// <para>
/// This is one of the few places that catches <see cref="Exception"/> (code-style.md): extensions belong to
/// other authors. A caller that cancels its own token gets an <see cref="OperationCanceledException"/> and
/// the extension is not blamed. An extension that returns <c>null</c> breaks its contract and counts as a
/// failure. The circuit is kept per concrete extension type, in memory, so a restart starts clean.
/// </para>
/// <para>Thread-safe. Register one instance for the whole server.</para>
/// </remarks>
public sealed class SafeExtensionInvoker : IExtensionInvoker, IExtensionQuarantine
{
    private readonly ConcurrentDictionary<Type, ExtensionCircuit> _circuits = new();
    private readonly ExtensionInvokerOptions _options;
    private readonly TimeProvider _clock;
    private readonly IExtensionFailureLog _log;

    /// <summary>Creates the invoker.</summary>
    /// <param name="options">The timeout, failure threshold, and cool-down.</param>
    /// <param name="clock">The clock for the timeout and the cool-down.</param>
    /// <param name="log">Where failures and state changes are recorded.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <c>null</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the timeout is not positive, the threshold is below 1, or the cool-down is negative.
    /// </exception>
    public SafeExtensionInvoker(ExtensionInvokerOptions options, TimeProvider clock, IExtensionFailureLog log)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.CallTimeout, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.FailureThreshold, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.CoolDown, TimeSpan.Zero);

        _options = options;
        _clock = clock;
        _log = log;
    }

    /// <inheritdoc/>
    public Task<Result<TResult>> InvokeAsync<TExtension, TResult>(
        TExtension extension,
        Func<TExtension, CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default)
        where TExtension : class, IExtension
    {
        ArgumentNullException.ThrowIfNull(extension);
        ArgumentNullException.ThrowIfNull(operation);
        return InvokeCoreAsync(extension, operation, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<Result<TResult>> InvokeAsync<TExtension, TResult>(
        TExtension extension,
        Func<TExtension, CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken = default)
        where TExtension : class, IExtension
    {
        ArgumentNullException.ThrowIfNull(extension);
        ArgumentNullException.ThrowIfNull(operation);
        return InvokeCoreAsync(extension, (e, token) => operation(e, token).AsTask(), cancellationToken);
    }

    /// <inheritdoc/>
    public bool IsQuarantined(Type extensionType)
    {
        ArgumentNullException.ThrowIfNull(extensionType);
        return _circuits.TryGetValue(extensionType, out var circuit)
            && circuit.IsQuarantined(_clock.GetUtcNow(), _options.CoolDown);
    }

    /// <inheritdoc/>
    public IReadOnlyList<ExtensionHealth> GetUnhealthy() =>
        [.. _circuits.Select(pair => pair.Value.Snapshot(pair.Key, _options.CoolDown)).OfType<ExtensionHealth>()];

    private async Task<Result<TResult>> InvokeCoreAsync<TExtension, TResult>(
        TExtension extension,
        Func<TExtension, CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken)
        where TExtension : class, IExtension
    {
        cancellationToken.ThrowIfCancellationRequested();

        var type = extension.GetType();
        var circuit = _circuits.GetOrAdd(type, static _ => new ExtensionCircuit());
        var admission = circuit.TryEnter(_clock.GetUtcNow(), _options.CoolDown, out var halfOpened);
        if (halfOpened)
        {
            _log.CircuitChanged(type, CircuitState.HalfOpen);
        }

        if (admission == Admission.Refused)
        {
            return PluginErrors.ExtensionQuarantined;
        }

        var probe = admission == Admission.Probe;
        using var timeout = new CancellationTokenSource(_options.CallTimeout, _clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = linked.Token.Register(static state => ((TaskCompletionSource)state!).TrySetResult(), stopped);

        // Task.Run: an extension that blocks before its first await must not hold the caller's thread.
        var callTask = Task.Run(() => operation(extension, linked.Token), CancellationToken.None);

        ExtensionFailureKind kind;
        Exception? exception = null;
        try
        {
            if (await Task.WhenAny(callTask, stopped.Task) != callTask)
            {
                // Abandoned: nobody awaits it any more, so its eventual exception must not go unobserved.
                _ = callTask.ContinueWith(
                    static task => _ = task.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
                cancellationToken.ThrowIfCancellationRequested();
                kind = ExtensionFailureKind.Timeout;
            }
            else
            {
                var value = await callTask;
                if (value is not null)
                {
                    CircuitChanged(type, circuit.RecordSuccess(probe));
                    return Result.Success(value);
                }

                kind = ExtensionFailureKind.Exception;
                exception = new InvalidOperationException("The extension returned null.");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (probe)
            {
                circuit.AbandonProbe();
            }

            throw;
        }
        catch (Exception ex)
        {
            if (timeout.IsCancellationRequested && ex is OperationCanceledException)
            {
                kind = ExtensionFailureKind.Timeout;
            }
            else
            {
                kind = ExtensionFailureKind.Exception;
                exception = ex;
            }
        }

        _log.CallFailed(type, kind, exception);
        CircuitChanged(type, circuit.RecordFailure(probe, kind, _clock.GetUtcNow(), _options.FailureThreshold));
        return kind == ExtensionFailureKind.Timeout ? PluginErrors.ExtensionTimedOut : PluginErrors.ExtensionFailed;
    }

    private void CircuitChanged(Type type, CircuitState? changedTo)
    {
        if (changedTo is { } state)
        {
            _log.CircuitChanged(type, state);
        }
    }
}
