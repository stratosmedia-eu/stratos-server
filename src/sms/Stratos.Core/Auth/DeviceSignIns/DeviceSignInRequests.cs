// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Net;
using Stratos.Core.Results;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Auth.DeviceSignIns;

/// <summary>
/// The device sign-in requests that wait for approval (AUTH-07, DECISIONS.md D-42), in memory: a request lives five
/// minutes, so a restart of the server only makes a TV start again. Both codes are kept as SHA-256 hashes only.
/// </summary>
/// <param name="time">The clock.</param>
/// <remarks>
/// One use: the poll that finds a request approved takes it away. Limits: <see cref="MaxOpenPerAddress"/> open requests
/// per client address (an IPv6 address counts with its whole /64), <see cref="MaxOpen"/> on the whole server (of which
/// <see cref="ReservedForHomeNetwork"/> only callers on the home network can fill), and the poll interval (a poll that comes too soon
/// gets <see cref="DeviceSignInState.SlowDown"/> and makes the interval five seconds longer, RFC 8628 section 3.5).
/// </remarks>
public sealed class DeviceSignInRequests(TimeProvider time)
{
    /// <summary>The longest device code the poll looks at.</summary>
    public const int MaxDeviceCodeLength = RefreshTokenSecret.MaxLength;

    /// <summary>The most requests one client address may have open at once.</summary>
    public const int MaxOpenPerAddress = 5;

    /// <summary>The most requests the server keeps open at once.</summary>
    public const int MaxOpen = 1000;

    /// <summary>How many of <see cref="MaxOpen"/> are kept for callers on the home network, so that callers outside cannot block the TVs at home.</summary>
    public const int ReservedForHomeNetwork = 200;

    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _byDeviceCode = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Entry> _byUserCode = new(StringComparer.Ordinal);

    /// <summary>Gets how long a request lives.</summary>
    public static TimeSpan Lifetime { get; } = TimeSpan.FromMinutes(5);

    /// <summary>Gets the first interval between two polls.</summary>
    public static TimeSpan Interval { get; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets how much longer the interval gets after each poll that came too soon.</summary>
    public static TimeSpan SlowDownStep { get; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets how much earlier than the interval a poll may come without being too soon (timers on TVs are not exact).</summary>
    public static TimeSpan PollTolerance { get; } = TimeSpan.FromSeconds(1);

    /// <summary>Opens a request for a device.</summary>
    /// <param name="deviceId">The install's Device ID.</param>
    /// <param name="name">The device's name, already checked.</param>
    /// <param name="client">The app, already checked.</param>
    /// <param name="clientVersion">The app's version, already checked.</param>
    /// <param name="caller">Where the device asks from.</param>
    /// <param name="outsideHomeNetwork">Whether the device is outside the home network as the administration port counts it (D-37); shown to the approver.</param>
    /// <returns>The codes, or <see cref="DeviceSignInErrors.TooManyRequests"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a text or <paramref name="caller"/> is <c>null</c>.</exception>
    public Result<DeviceSignInStart> Start(Guid deviceId, string name, string client, string clientVersion, CallerOrigin caller, bool outsideHomeNetwork = false)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(clientVersion);
        ArgumentNullException.ThrowIfNull(caller);

        var now = time.GetUtcNow();
        lock (_gate)
        {
            RemoveExpired(now);
            var group = AddressGroup(caller.Address);
            if (_byDeviceCode.Count >= (caller.IsLocalNetwork ? MaxOpen : MaxOpen - ReservedForHomeNetwork)
                || _byDeviceCode.Values.Count(entry => string.Equals(AddressGroup(entry.Device.Caller.Address), group, StringComparison.Ordinal)) >= MaxOpenPerAddress)
            {
                return DeviceSignInErrors.TooManyRequests;
            }

            string userCode;
            do
            {
                userCode = NewUserCode();
            }
            while (_byUserCode.ContainsKey(Key(userCode)));

            var (deviceCode, _) = RefreshTokenSecret.New();
            var device = new WaitingDevice(deviceId, name, client, clientVersion, caller, now + Lifetime, outsideHomeNetwork);
            var entry = new Entry(Key(deviceCode), Key(userCode), device) { LastPollAt = now, Interval = Interval };
            _byDeviceCode.Add(entry.DeviceKey, entry);
            _byUserCode.Add(entry.UserKey, entry);
            return new DeviceSignInStart(deviceCode, userCode, device.ExpiresAt, Interval);
        }
    }

    /// <summary>Finds the device that waits behind a user code, as long as nobody has answered it.</summary>
    /// <param name="userCode">The user code, normalized (<see cref="DeviceUserCode.Normalize"/>).</param>
    /// <returns>The device, or <c>null</c>.</returns>
    public WaitingDevice? Find(string userCode)
    {
        ArgumentNullException.ThrowIfNull(userCode);
        lock (_gate)
        {
            return FindOpen(userCode, time.GetUtcNow())?.Device;
        }
    }

    /// <summary>Approves a waiting device for an account; the device's next poll gets the tokens.</summary>
    /// <param name="userCode">The user code, normalized.</param>
    /// <param name="accountId">The account the device signs in to.</param>
    /// <returns><c>true</c> when this call answered the request; <c>false</c> when no open request has this code.</returns>
    public bool Approve(string userCode, Guid accountId) => Answer(userCode, DeviceSignInState.Approved, accountId);

    /// <summary>Refuses a waiting device; its next poll learns it and stops.</summary>
    /// <param name="userCode">The user code, normalized.</param>
    /// <returns><c>true</c> when this call answered the request; <c>false</c> when no open request has this code.</returns>
    public bool Deny(string userCode) => Answer(userCode, DeviceSignInState.Denied, Guid.Empty);

    /// <summary>Polls a request with its device code.</summary>
    /// <param name="deviceCode">The device code as the device sent it.</param>
    /// <returns>What the poll finds. An approved or refused request is taken away by this poll.</returns>
    public DeviceSignInPoll Poll(string? deviceCode)
    {
        if (deviceCode is not { Length: > 0 and <= MaxDeviceCodeLength })
        {
            return new DeviceSignInPoll(DeviceSignInState.Expired);
        }

        var now = time.GetUtcNow();
        lock (_gate)
        {
            if (!_byDeviceCode.TryGetValue(Key(deviceCode), out var entry))
            {
                return new DeviceSignInPoll(DeviceSignInState.Expired);
            }

            if (now >= entry.Device.ExpiresAt)
            {
                Remove(entry);
                return new DeviceSignInPoll(DeviceSignInState.Expired);
            }

            if (now - entry.LastPollAt < entry.Interval - PollTolerance)
            {
                entry.LastPollAt = now;
                entry.Interval += SlowDownStep;
                return new DeviceSignInPoll(DeviceSignInState.SlowDown);
            }

            entry.LastPollAt = now;
            switch (entry.State)
            {
                case DeviceSignInState.Approved:
                    Remove(entry);
                    return new DeviceSignInPoll(DeviceSignInState.Approved, entry.Device, entry.AccountId);
                case DeviceSignInState.Denied:
                    Remove(entry);
                    return new DeviceSignInPoll(DeviceSignInState.Denied);
                default:
                    return new DeviceSignInPoll(DeviceSignInState.Pending);
            }
        }
    }

    /// <summary>The unit the per-address limit counts: an IPv4 address, or the /64 of an IPv6 address (one household's, or one attacker's); a tunnelled device's address whole.</summary>
    /// <param name="address">The client address as text, or <c>null</c> when unknown.</param>
    /// <returns>A key for the group.</returns>
    internal static string AddressGroup(string? address)
    {
        if (address is null || !IPAddress.TryParse(address, out var ip))
        {
            return address ?? "?";
        }

        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        // A tunnelled device's address (discard prefix 100::/64) is per device key, never a household's: keep it whole.
        return ip.AddressFamily == AddressFamily.InterNetworkV6 && !DiscardPrefix.Contains(ip)
            ? Convert.ToHexString(ip.GetAddressBytes(), 0, 8) + "/64"
            : ip.ToString();
    }

    private static string NewUserCode()
    {
        Span<char> letters = stackalloc char[DeviceUserCode.Length];
        for (var index = 0; index < letters.Length; index++)
        {
            letters[index] = DeviceUserCode.Alphabet[RandomNumberGenerator.GetInt32(DeviceUserCode.Alphabet.Length)];
        }

        return new string(letters);
    }

    private static string Key(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));

    private bool Answer(string userCode, DeviceSignInState state, Guid accountId)
    {
        ArgumentNullException.ThrowIfNull(userCode);
        lock (_gate)
        {
            if (FindOpen(userCode, time.GetUtcNow()) is not { } entry)
            {
                return false;
            }

            entry.State = state;
            entry.AccountId = accountId;

            // An answered code cannot be answered again, nor be looked up.
            _byUserCode.Remove(entry.UserKey);
            return true;
        }
    }

    private Entry? FindOpen(string userCode, DateTimeOffset now) =>
        _byUserCode.TryGetValue(Key(userCode), out var entry) && entry.State == DeviceSignInState.Pending && now < entry.Device.ExpiresAt
            ? entry
            : null;

    private void RemoveExpired(DateTimeOffset now)
    {
        foreach (var entry in _byDeviceCode.Values.Where(entry => now >= entry.Device.ExpiresAt).ToArray())
        {
            Remove(entry);
        }
    }

    private void Remove(Entry entry)
    {
        _byDeviceCode.Remove(entry.DeviceKey);

        // An answered request gave its user code up, and a newer request may show the same code now.
        if (_byUserCode.TryGetValue(entry.UserKey, out var holder) && ReferenceEquals(holder, entry))
        {
            _byUserCode.Remove(entry.UserKey);
        }
    }

    private sealed class Entry(string deviceKey, string userKey, WaitingDevice device)
    {
        public string DeviceKey { get; } = deviceKey;

        public string UserKey { get; } = userKey;

        public WaitingDevice Device { get; } = device;

        public DeviceSignInState State { get; set; } = DeviceSignInState.Pending;

        public Guid AccountId { get; set; }

        public DateTimeOffset LastPollAt { get; set; }

        public TimeSpan Interval { get; set; }
    }
}
