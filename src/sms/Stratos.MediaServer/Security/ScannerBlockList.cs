// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Stratos.Core.Net;
using Stratos.MediaServer.Network;

namespace Stratos.MediaServer.Security;

/// <summary>
/// The temporary blocks of callers outside the home network that probed for known weak spots or ran into the sign-in
/// limit (SEC-08.3, DECISIONS.md D-25).
/// </summary>
/// <remarks>
/// <para>Privacy: the list is in memory only, so nothing reaches the database, a log or a backup, and a restart ends all blocks.
/// A caller is keyed by an HMAC-SHA-256 of its address. The key is derived from a random secret of this server process and the
/// day number, so the salt changes every day and no two servers agree on a hash; a block is looked up under each day it could
/// have been made on. The raw address is never stored and never logged.</para>
/// <para>Never blocked: callers on the home network, the machine itself, the configured trusted proxies, and callers whose
/// address is unknown.</para>
/// </remarks>
internal sealed partial class ScannerBlockList
{
    /// <summary>The most blocks kept; when it is reached the oldest ends first.</summary>
    public const int MaxBlocks = 50_000;

    private const int IdLength = 12;

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly byte[] _secret = RandomNumberGenerator.GetBytes(32);
    private readonly IOptions<ScannerOptions> _options;
    private readonly ScannerSettings _settings;
    private readonly TrustedProxies _proxies;
    private readonly TimeProvider _time;
    private readonly ILogger<ScannerBlockList> _logger;
    private readonly ConcurrentDictionary<long, byte[]> _dayKeys = new();
    private DateTimeOffset _lastPurge;
    private int _warnedProxy;

    /// <summary>Initializes a new instance of the <see cref="ScannerBlockList"/> class.</summary>
    /// <param name="options">The scanner options.</param>
    /// <param name="settings">The scanner switch and block duration as they are now.</param>
    /// <param name="network">The network options, for the trusted proxies.</param>
    /// <param name="time">The clock.</param>
    /// <param name="logger">The logger.</param>
    public ScannerBlockList(IOptions<ScannerOptions> options, ScannerSettings settings, IOptions<NetworkOptions> network, TimeProvider time, ILogger<ScannerBlockList> logger)
    {
        _options = options;
        _settings = settings;
        _proxies = new TrustedProxies(network.Value.TrustedProxies);
        _time = time;
        _logger = logger;
    }

    /// <summary>Tells whether the request's caller can be blocked at all.</summary>
    /// <param name="context">The request.</param>
    /// <returns><see langword="true"/> for a caller outside the home network with a known address that is not a trusted proxy.</returns>
    public bool CanBlock(HttpContext context) => Resolve(context) is not null;

    /// <summary>Gets a value indicating whether no block exists, so that a request needs no further check.</summary>
    public bool IsEmpty => _entries.IsEmpty;

    /// <summary>Tells whether the request's caller is blocked right now.</summary>
    /// <param name="context">The request.</param>
    /// <returns><see langword="true"/> while a block lasts.</returns>
    public bool IsBlocked(HttpContext context)
    {
        if (!_settings.Enabled || _entries.IsEmpty || Resolve(context) is not { } address)
        {
            return false;
        }

        var now = _time.GetUtcNow();
        if (_entries.TryGetValue(Hash(address, PermanentDay), out var permanent) && permanent.ExpiresAt > now)
        {
            return true;
        }

        for (var back = 0; back <= MaxRotatingDays + 1; back++)
        {
            if (_entries.TryGetValue(Hash(address, DayOf(now) - back), out var entry) && entry.ExpiresAt > now)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Blocks the request's caller, when it can be blocked and the reason's duration is above zero.</summary>
    /// <param name="context">The request.</param>
    /// <param name="reason">Why: <c>trap</c> or <c>signin</c>.</param>
    /// <returns><see langword="true"/> when a block was made or extended.</returns>
    public bool Flag(HttpContext context, string reason)
    {
        // A trap block lasts BlockDays (0 = until removed); a sign-in block lasts SignInBlockMinutes (0 = no such block).
        var forever = reason != "signin" && _settings.BlockDays == 0;
        var duration = reason == "signin" ? TimeSpan.FromMinutes(_options.Value.SignInBlockMinutes) : TimeSpan.FromDays(_settings.BlockDays);
        if (!_settings.Enabled || (!forever && duration <= TimeSpan.Zero) || Resolve(context) is not { } address)
        {
            return false;
        }

        var now = _time.GetUtcNow();
        if (_entries.Count >= MaxBlocks || now - _lastPurge > TimeSpan.FromMinutes(1))
        {
            Purge(now);
        }

        // The key rotates daily so that no address can be recovered from it. A block that lasts longer than the lookups
        // reach back uses one fixed key instead (the list is in memory only and ends with a restart).
        var permanent = forever || duration > TimeSpan.FromDays(MaxRotatingDays);
        var hash = Hash(address, permanent ? PermanentDay : DayOf(now));
        _entries[hash] = new Entry(reason, now, forever ? DateTimeOffset.MaxValue : now + duration);
        return true;
    }

    /// <summary>Lists the blocks that last, newest first.</summary>
    /// <returns>The blocks, without any address.</returns>
    public IReadOnlyList<ScannerBlock> List()
    {
        var now = _time.GetUtcNow();
        return [.. _entries
            .Where(each => each.Value.ExpiresAt > now)
            .OrderByDescending(each => each.Value.BlockedAt)
            .Select(each => new ScannerBlock(each.Key[..IdLength], each.Value.Reason, each.Value.BlockedAt, each.Value.ExpiresAt))];
    }

    /// <summary>Ends one block.</summary>
    /// <param name="id">The identifier from <see cref="List"/>.</param>
    /// <returns><see langword="true"/> when a block was removed.</returns>
    public bool Clear(string id)
    {
        var removed = false;
        foreach (var key in id.Length == IdLength ? _entries.Keys.Where(key => key.StartsWith(id, StringComparison.Ordinal)).ToArray() : [])
        {
            removed |= _entries.TryRemove(key, out _);
        }

        return removed;
    }

    /// <summary>Ends every block.</summary>
    /// <returns>How many blocks ended.</returns>
    public int ClearAll()
    {
        var count = _entries.Count;
        _entries.Clear();
        return count;
    }

    private IPAddress? Resolve(HttpContext context)
    {
        // Through a trusted proxy that named the client: that client. Anyone else: the connection's own peer, which is never
        // blocked when it is this machine or on the home network, whatever forwarding headers it sends (a LAN reverse
        // proxy that is not listed as trusted would otherwise get the whole server blocked).
        if (context.Features.Get<ProxiedRequestFeature>() is { ClientFound: true })
        {
            if (RequestOrigin.GetCaller(context) is { IsLocalNetwork: false, Address: { } text } && IPAddress.TryParse(text, out var client))
            {
                return Prefix(client);
            }

            return null;
        }

        if (RequestOrigin.GetClientAddress(context) is not { } peer || IPAddress.IsLoopback(peer) || LocalNetworks.Contains(peer) || _proxies.Contains(peer))
        {
            if (RequestOrigin.GetClientAddress(context) is { } lan && (IPAddress.IsLoopback(lan) || LocalNetworks.Contains(lan)) && !_proxies.Contains(lan) && HasForwarding(context)
                && Interlocked.Exchange(ref _warnedProxy, 1) == 0)
            {
                LogUntrustedProxy(_logger);
            }

            return null;
        }

        return Prefix(peer);
    }

    private static bool HasForwarding(HttpContext context) =>
        context.Request.Headers.ContainsKey(ForwardedHeaderParser.XForwardedForHeaderName) || context.Request.Headers.ContainsKey(ForwardedHeaderParser.ForwardedHeaderName);

    // An IPv6 caller owns a whole /64: the block and the key use the prefix, so a new address inside it is the same caller.
    // Except a tunnelled device: its address is from the discard prefix 100::/64, where each device key has its own address
    // (TUNNEL.md section 7), so one device's block must not take the others'.
    private static IPAddress Prefix(IPAddress address)
    {
        var normal = LocalNetworks.Normalize(address);
        if (normal.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6 || DiscardPrefix.Contains(normal))
        {
            return normal;
        }

        var bytes = normal.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes);
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning,
        Message = "Requests with forwarding headers arrive from an address on the home network that is not in Stratos:Network:TrustedProxies. Scanner blocks cannot tell the clients apart, so none is made for them. List the reverse proxy there.")]
    private static partial void LogUntrustedProxy(ILogger logger);

    private const int MaxRotatingDays = 30;
    private const long PermanentDay = -1;

    private static long DayOf(DateTimeOffset moment) => moment.ToUnixTimeSeconds() / 86400;

    private string Hash(IPAddress address, long day)
    {
        var key = _dayKeys.GetOrAdd(day, static (each, secret) => HMACSHA256.HashData(secret, Encoding.ASCII.GetBytes(each.ToString(CultureInfo.InvariantCulture))), _secret);
        return Convert.ToHexString(HMACSHA256.HashData(key, address.GetAddressBytes()));
    }

    private void Purge(DateTimeOffset now)
    {
        _lastPurge = now;
        foreach (var pair in _entries.Where(each => each.Value.ExpiresAt <= now))
        {
            _entries.TryRemove(pair.Key, out _);
        }

        foreach (var day in _dayKeys.Keys.Where(day => day >= 0 && day < DayOf(now) - MaxRotatingDays - 2))
        {
            _dayKeys.TryRemove(day, out _);
        }

        // Still full: the oldest blocks end first, so the list cannot grow without a bound.
        // A tenth goes at once, so the sort does not run again for every block that follows.
        var excess = _entries.Count - (MaxBlocks - 1);
        if (excess > 0)
        {
            foreach (var pair in _entries.OrderBy(each => each.Value.BlockedAt).Take(Math.Max(excess, MaxBlocks / 10)))
            {
                _entries.TryRemove(pair.Key, out _);
            }
        }
    }

    private sealed record Entry(string Reason, DateTimeOffset BlockedAt, DateTimeOffset ExpiresAt);
}
