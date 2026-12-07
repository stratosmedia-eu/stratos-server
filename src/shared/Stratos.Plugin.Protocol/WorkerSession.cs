// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Grpc.Core;
using Stratos.Plugin.Protocol.V1;

namespace Stratos.Plugin.Protocol;

/// <summary>
/// The rules a worker applies to every incoming call, in one place: the launch token, the handshake first and only
/// once, and only the agreed capabilities after it. A .NET worker asks <see cref="Admit"/> before each call (an
/// interceptor) and reports its handshake answer to <see cref="TryComplete"/>. Safe for concurrent calls.
/// </summary>
/// <param name="token">The launch token the host wrote to the worker's standard input.</param>
public sealed class WorkerSession(string token)
{
    private static readonly string _workerService = PluginWorker.Descriptor.FullName;
    private static readonly Dictionary<string, string> _capabilityByService = new(StringComparer.Ordinal)
    {
        [MetadataProvider.Descriptor.FullName] = WorkerProtocol.MetadataProviderCapability,
        [VideoMetadataEnricher.Descriptor.FullName] = WorkerProtocol.VideoEnricherCapability,
    };

    private readonly string _token = LaunchToken.IsWellFormed(token)
        ? token
        : throw new ArgumentException("The launch token is not well formed.", nameof(token));

    private HandshakeResponse? _agreed;

    /// <summary>Gets the handshake's answer once it has been given, else <c>null</c>.</summary>
    public HandshakeResponse? Agreed => Volatile.Read(ref _agreed);

    /// <summary>Gets the capability a service belongs to, or <c>null</c> for <c>PluginWorker</c> and unknown services.</summary>
    /// <param name="serviceFullName">The service's full name, for example <c>stratos.plugin.v1.MetadataProvider</c>.</param>
    /// <returns>The capability name.</returns>
    public static string? CapabilityOf(string serviceFullName) => _capabilityByService.GetValueOrDefault(serviceFullName);

    /// <summary>Decides whether a call may run.</summary>
    /// <param name="method">The call's method, as gRPC names it: <c>/stratos.plugin.v1.PluginWorker/Ping</c>.</param>
    /// <param name="authorization">The call's <see cref="WorkerProtocol.AuthorizationKey"/> value, or <c>null</c>.</param>
    /// <returns>
    /// <c>null</c> when the call may run; <see cref="StatusCode.Unauthenticated"/> without the launch token;
    /// <see cref="StatusCode.FailedPrecondition"/> for anything but the handshake before it, for a second handshake, and
    /// for a service whose capability was not agreed; <see cref="StatusCode.Unimplemented"/> for an unknown service.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="method"/> is <c>null</c>.</exception>
    public StatusCode? Admit(string method, string? authorization)
    {
        ArgumentNullException.ThrowIfNull(method);
        if (!LaunchToken.Matches(authorization, _token))
        {
            return StatusCode.Unauthenticated;
        }

        var parts = method.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var service = parts.Length == 2 ? parts[0] : string.Empty;
        var isHandshake = service == _workerService && parts[1] == nameof(PluginWorker.PluginWorkerBase.Handshake);
        var agreed = Agreed;
        if (isHandshake || agreed is null)
        {
            return isHandshake && agreed is null ? null : StatusCode.FailedPrecondition;
        }

        if (service == _workerService)
        {
            return null;
        }

        return CapabilityOf(service) is not { } capability ? StatusCode.Unimplemented
            : agreed.Capabilities.Any(each => each.Name == capability) ? null
            : StatusCode.FailedPrecondition;
    }

    /// <summary>Records the handshake's answer. Only the first call succeeds.</summary>
    /// <param name="response">The answer the worker gives.</param>
    /// <returns><c>true</c> when this was the first handshake; <c>false</c> when one was already completed.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="response"/> is <c>null</c>.</exception>
    public bool TryComplete(HandshakeResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        return Interlocked.CompareExchange(ref _agreed, response, null) is null;
    }
}
