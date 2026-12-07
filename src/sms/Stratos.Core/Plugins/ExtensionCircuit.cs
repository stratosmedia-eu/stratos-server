// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Plugins;

/// <summary>
/// The circuit breaker of one extension. Every member takes the lock, so any number of threads may call.
/// </summary>
/// <remarks>
/// Closed → Open after <c>threshold</c> failures in a row → HalfOpen once the cool-down has passed, with
/// exactly one trial call (the probe) → Closed when the probe succeeds, Open again when it fails. Only the
/// probe decides in HalfOpen; calls that were admitted earlier and finish late do not change the state.
/// </remarks>
internal sealed class ExtensionCircuit
{
    private readonly object _gate = new();
    private CircuitState _state = CircuitState.Closed;
    private int _failures;
    private ExtensionFailureKind? _lastFailure;
    private DateTimeOffset? _openedAt;
    private bool _probeInFlight;

    /// <summary>Decides whether a call may go through.</summary>
    /// <param name="now">The current time.</param>
    /// <param name="coolDown">How long the circuit stays open.</param>
    /// <param name="halfOpened">Set when this call moved the circuit from open to half-open.</param>
    /// <returns>How the call is admitted, or that it is refused.</returns>
    public Admission TryEnter(DateTimeOffset now, TimeSpan coolDown, out bool halfOpened)
    {
        halfOpened = false;
        lock (_gate)
        {
            switch (_state)
            {
                case CircuitState.Closed:
                    return Admission.Allowed;
                case CircuitState.Open when now - _openedAt!.Value >= coolDown:
                    _state = CircuitState.HalfOpen;
                    _probeInFlight = true;
                    halfOpened = true;
                    return Admission.Probe;
                case CircuitState.HalfOpen when !_probeInFlight:
                    _probeInFlight = true;
                    return Admission.Probe;
                default:
                    return Admission.Refused;
            }
        }
    }

    /// <summary>Records that an admitted call succeeded.</summary>
    /// <param name="probe">Whether the call was the trial call.</param>
    /// <returns><see cref="CircuitState.Closed"/> when the circuit just closed, otherwise <c>null</c>.</returns>
    public CircuitState? RecordSuccess(bool probe)
    {
        lock (_gate)
        {
            if (probe && _state == CircuitState.HalfOpen)
            {
                Close();
                return CircuitState.Closed;
            }

            if (_state == CircuitState.Closed)
            {
                _failures = 0;
            }

            return null;
        }
    }

    /// <summary>Records that an admitted call failed.</summary>
    /// <param name="probe">Whether the call was the trial call.</param>
    /// <param name="kind">How it failed.</param>
    /// <param name="now">The current time.</param>
    /// <param name="threshold">How many failures in a row open the circuit.</param>
    /// <returns><see cref="CircuitState.Open"/> when the circuit just opened, otherwise <c>null</c>.</returns>
    public CircuitState? RecordFailure(bool probe, ExtensionFailureKind kind, DateTimeOffset now, int threshold)
    {
        lock (_gate)
        {
            _lastFailure = kind;
            if (probe && _state == CircuitState.HalfOpen)
            {
                _failures++;
                Open(now);
                return CircuitState.Open;
            }

            if (_state != CircuitState.Closed)
            {
                return null;
            }

            _failures++;
            if (_failures < threshold)
            {
                return null;
            }

            Open(now);
            return CircuitState.Open;
        }
    }

    /// <summary>Gives the trial call back when the caller canceled it, so the next call can try again.</summary>
    public void AbandonProbe()
    {
        lock (_gate)
        {
            _probeInFlight = false;
        }
    }

    /// <summary>Gets whether a call would be refused at <paramref name="now"/>.</summary>
    /// <param name="now">The current time.</param>
    /// <param name="coolDown">How long the circuit stays open.</param>
    /// <returns><c>true</c> when the circuit would refuse.</returns>
    public bool IsQuarantined(DateTimeOffset now, TimeSpan coolDown)
    {
        lock (_gate)
        {
            return _state switch
            {
                CircuitState.Open => now - _openedAt!.Value < coolDown,
                CircuitState.HalfOpen => _probeInFlight,
                _ => false,
            };
        }
    }

    /// <summary>Takes a consistent snapshot, or <c>null</c> when the extension is healthy and has no failures.</summary>
    /// <param name="extensionType">The concrete type of the extension.</param>
    /// <param name="coolDown">How long the circuit stays open.</param>
    /// <returns>The snapshot, or <c>null</c>.</returns>
    public ExtensionHealth? Snapshot(Type extensionType, TimeSpan coolDown)
    {
        lock (_gate)
        {
            if (_state == CircuitState.Closed && _failures == 0)
            {
                return null;
            }

            var quarantined = _state != CircuitState.Closed;
            return new ExtensionHealth(
                extensionType,
                _state,
                _failures,
                _lastFailure,
                quarantined ? _openedAt : null,
                quarantined ? _openedAt + coolDown : null);
        }
    }

    private void Open(DateTimeOffset now)
    {
        _state = CircuitState.Open;
        _openedAt = now;
        _probeInFlight = false;
    }

    private void Close()
    {
        _state = CircuitState.Closed;
        _failures = 0;
        _openedAt = null;
        _probeInFlight = false;
    }

    /// <summary>What <see cref="TryEnter"/> decided.</summary>
    internal enum Admission
    {
        /// <summary>The circuit is closed: the call goes through.</summary>
        Allowed,

        /// <summary>The call is the single trial call of a half-open circuit.</summary>
        Probe,

        /// <summary>The circuit refuses the call.</summary>
        Refused,
    }
}
