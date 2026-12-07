// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>
/// What a server remembers of the sessions its relay opened (audit A7, M1). The relay is not trusted (D-32), so
/// <see cref="RelayServerConnection"/> hands the handler a message only for a session this tracker accepted, in the order
/// the protocol allows, and within the limits the relay itself keeps: at most <see cref="RelayProtocol.MaxSessionsPerServer"/>
/// sessions, <see cref="RelayProtocol.MaxSessionsPerClient"/> per client key, one offer and one start signal per session, and
/// <see cref="RelayProtocol.MaxCandidateMessagesPerSide"/> candidate messages. A session ends with a close from either side or
/// <see cref="RelayProtocol.SessionLifetimeMs"/> after it opened.
/// </summary>
internal sealed class RelaySessionTracker(TimeProvider timeProvider)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Entry> _sessions = new(StringComparer.Ordinal);

    /// <summary>Forgets every session: a new connection starts with none.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _sessions.Clear();
        }
    }

    /// <summary>Removes the sessions whose lifetime is over.</summary>
    /// <returns>Their IDs, so the handler can be told they ended.</returns>
    public string[] TakeExpired()
    {
        lock (_gate)
        {
            var now = timeProvider.GetTimestamp();
            var expired = _sessions.Where(pair => timeProvider.GetElapsedTime(pair.Value.OpenedAt, now) >= Lifetime).Select(pair => pair.Key).ToArray();
            foreach (var id in expired)
            {
                _sessions.Remove(id);
            }

            return expired;
        }
    }

    /// <summary>Accepts a session the relay opened for an allowed client key.</summary>
    /// <param name="session">The session ID.</param>
    /// <param name="clientKey">The client's key.</param>
    /// <returns><c>true</c> when accepted; <c>false</c> for a duplicate ID or when a limit is reached.</returns>
    public bool TryOpen(string session, string clientKey)
    {
        lock (_gate)
        {
            if (_sessions.Count >= RelayProtocol.MaxSessionsPerServer || _sessions.ContainsKey(session)
                || _sessions.Values.Count(entry => string.Equals(entry.ClientKey, clientKey, StringComparison.Ordinal)) >= RelayProtocol.MaxSessionsPerClient)
            {
                return false;
            }

            _sessions.Add(session, new Entry(clientKey, timeProvider.GetTimestamp()));
            return true;
        }
    }

    /// <summary>Accepts the client's offer: once per session.</summary>
    /// <param name="session">The session ID.</param>
    /// <returns><c>true</c> when the session is open and had no offer yet.</returns>
    public bool TryOffer(string session)
    {
        lock (_gate)
        {
            if (!_sessions.TryGetValue(session, out var entry) || entry.Offered)
            {
                return false;
            }

            entry.Offered = true;
            return true;
        }
    }

    /// <summary>Notes that the server answered the session's offer.</summary>
    /// <param name="session">The session ID.</param>
    /// <returns><c>true</c> when the session is open, was offered and had no answer yet.</returns>
    public bool TryAnswered(string session)
    {
        lock (_gate)
        {
            if (!_sessions.TryGetValue(session, out var entry) || !entry.Offered || entry.Answered)
            {
                return false;
            }

            entry.Answered = true;
            return true;
        }
    }

    /// <summary>Accepts one more candidate message from the client: after the offer, at most four.</summary>
    /// <param name="session">The session ID.</param>
    /// <returns><c>true</c> when within the limit.</returns>
    public bool TryCandidates(string session)
    {
        lock (_gate)
        {
            if (!_sessions.TryGetValue(session, out var entry) || !entry.Offered || entry.CandidateMessages >= RelayProtocol.MaxCandidateMessagesPerSide)
            {
                return false;
            }

            entry.CandidateMessages++;
            return true;
        }
    }

    /// <summary>Accepts the start signal: once per session, after the server answered.</summary>
    /// <param name="session">The session ID.</param>
    /// <returns><c>true</c> when the session is open, answered and not started yet.</returns>
    public bool TryPunchStart(string session)
    {
        lock (_gate)
        {
            if (!_sessions.TryGetValue(session, out var entry) || !entry.Answered || entry.Started)
            {
                return false;
            }

            entry.Started = true;
            return true;
        }
    }

    /// <summary>Forgets a session that ended.</summary>
    /// <param name="session">The session ID.</param>
    /// <returns><c>true</c> when it was known.</returns>
    public bool Close(string session)
    {
        lock (_gate)
        {
            return _sessions.Remove(session);
        }
    }

    private static TimeSpan Lifetime { get; } = TimeSpan.FromMilliseconds(RelayProtocol.SessionLifetimeMs);

    private sealed class Entry(string clientKey, long openedAt)
    {
        public string ClientKey { get; } = clientKey;

        public long OpenedAt { get; } = openedAt;

        public bool Offered { get; set; }

        public bool Answered { get; set; }

        public bool Started { get; set; }

        public int CandidateMessages { get; set; }
    }
}
