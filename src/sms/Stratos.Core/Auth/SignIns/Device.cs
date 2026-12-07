// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Auth.SignIns;

/// <summary>
/// One app install an account signs in from (DECISIONS.md D-16, D-20). The owner sees and removes devices one by one;
/// removing one ends its sign-ins.
/// </summary>
/// <remarks>Immutable; <see cref="Create"/> is the only way to get one, so its texts are always valid.</remarks>
public sealed class Device
{
    /// <summary>The longest name, client, or client version, in characters.</summary>
    public const int MaxTextLength = 100;

    private Device(Guid accountId, Guid deviceId, string name, string client, string clientVersion, DateTimeOffset createdAt, DateTimeOffset lastSeenAt)
    {
        AccountId = accountId;
        DeviceId = deviceId;
        Name = name;
        Client = client;
        ClientVersion = clientVersion;
        CreatedAt = createdAt;
        LastSeenAt = lastSeenAt;
    }

    /// <summary>Gets the account the device signs in to.</summary>
    public Guid AccountId { get; }

    /// <summary>Gets the install's own Device ID, as the client sends it (D-20).</summary>
    public Guid DeviceId { get; }

    /// <summary>Gets the name the device gives itself ("Living room TV").</summary>
    public string Name { get; }

    /// <summary>Gets the app ("Stratos Media Player").</summary>
    public string Client { get; }

    /// <summary>Gets the app's version.</summary>
    public string ClientVersion { get; }

    /// <summary>Gets when the device first signed in to the account, in UTC.</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>Gets when the device last signed in or refreshed, in UTC.</summary>
    public DateTimeOffset LastSeenAt { get; }

    /// <summary>
    /// Checks what the client says about its device, before anything else of a sign-in is looked at: a sign-in with a
    /// broken device is refused the same way whatever its password (SEC-R4, M2).
    /// </summary>
    /// <param name="deviceId">The install's Device ID.</param>
    /// <param name="name">The device's name.</param>
    /// <param name="client">The app's name.</param>
    /// <param name="clientVersion">The app's version.</param>
    /// <returns>Success when <see cref="Create"/> would accept the same values, or <see cref="SignInErrors.DeviceInvalid"/>.</returns>
    public static Result Check(Guid deviceId, string? name, string? client, string? clientVersion) =>
        deviceId == Guid.Empty
        || DomainRules.NormalizeText(name, MaxTextLength) is null
        || DomainRules.NormalizeText(client, MaxTextLength) is null
        || DomainRules.NormalizeText(clientVersion, MaxTextLength) is null
            ? SignInErrors.DeviceInvalid
            : Result.Success();

    /// <summary>Creates a device from what the client says about itself.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="deviceId">The install's Device ID.</param>
    /// <param name="name">The device's name. Surrounding white space is removed.</param>
    /// <param name="client">The app's name.</param>
    /// <param name="clientVersion">The app's version.</param>
    /// <param name="seenAt">When the device was seen; also its creation time for a new device.</param>
    /// <returns>The device, or <see cref="SignInErrors.DeviceInvalid"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="accountId"/> is empty.</exception>
    public static Result<Device> Create(Guid accountId, Guid deviceId, string? name, string? client, string? clientVersion, DateTimeOffset seenAt)
    {
        DomainRules.RequireId(accountId, nameof(accountId));
        var validName = DomainRules.NormalizeText(name, MaxTextLength);
        var validClient = DomainRules.NormalizeText(client, MaxTextLength);
        var validVersion = DomainRules.NormalizeText(clientVersion, MaxTextLength);
        var now = seenAt.ToUniversalTime();
        return deviceId == Guid.Empty || validName is null || validClient is null || validVersion is null
            ? SignInErrors.DeviceInvalid
            : new Device(accountId, deviceId, validName, validClient, validVersion, now, now);
    }

    /// <summary>Creates a device from stored data.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="deviceId">The install's Device ID.</param>
    /// <param name="name">The device's name.</param>
    /// <param name="client">The app's name.</param>
    /// <param name="clientVersion">The app's version.</param>
    /// <param name="createdAt">When the device first signed in.</param>
    /// <param name="lastSeenAt">When it was last seen.</param>
    /// <returns>The device.</returns>
    /// <exception cref="ArgumentException">Thrown when the stored data breaks a rule, which only a damaged database can cause.</exception>
    public static Device Load(Guid accountId, Guid deviceId, string name, string client, string clientVersion, DateTimeOffset createdAt, DateTimeOffset lastSeenAt)
    {
        var device = Create(accountId, deviceId, name, client, clientVersion, createdAt);
        return device.IsFailure
            ? throw new ArgumentException("A stored device breaks the device rules.", nameof(name))
            : new Device(accountId, deviceId, device.Value.Name, device.Value.Client, device.Value.ClientVersion, createdAt.ToUniversalTime(), lastSeenAt.ToUniversalTime());
    }
}
