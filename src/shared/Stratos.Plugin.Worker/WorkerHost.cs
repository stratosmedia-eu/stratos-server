// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Protocol;
using Stratos.Plugin.Protocol.V1;

namespace Stratos.Plugin.Worker;

/// <summary>Hosts original .NET Abstractions implementations over the existing local worker protocol.</summary>
public static class WorkerHost
{
    /// <summary>Reads <c>STRATOS_PLUGIN_ENDPOINT</c> and the first stdin line as the launch token, serves local gRPC, and waits for shutdown.</summary>
    /// <param name="definition">Identity and implementations; no server or GPL project is required.</param>
    /// <param name="cancellationToken">Token to stop the worker.</param>
    /// <returns>Zero after graceful shutdown, or <see cref="InvalidLaunchExitCode"/> for invalid launch input.</returns>
    /// <exception cref="ArgumentException">The worker definition is invalid.</exception>
    /// <exception cref="OperationCanceledException">The worker is stopped through <paramref name="cancellationToken"/>.</exception>
    /// <remarks>The host supplies the endpoint in the environment and writes the launch token as the first stdin line. The token must not be passed as an argument or environment variable.</remarks>
    public static async Task<int> RunAsync(WorkerDefinition definition, CancellationToken cancellationToken = default)
    {
        Validate(definition);
        if (!WorkerEndpoint.TryParse(Environment.GetEnvironmentVariable(WorkerProtocol.EndpointVariable), out var endpoint))
        {
            await Console.Error.WriteLineAsync("A valid local worker endpoint is required.");
            return InvalidLaunchExitCode;
        }

        var token = await Console.In.ReadLineAsync(cancellationToken);
        if (token is null || !LaunchToken.IsWellFormed(token))
        {
            await Console.Error.WriteLineAsync("A valid launch token is required on standard input.");
            return InvalidLaunchExitCode;
        }

        // Explicit listeners only; no command-line URL can add a network port.
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], ContentRootPath = AppContext.BaseDirectory });
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.WebHost.ConfigureKestrel(server =>
        {
            if (endpoint.Kind == WorkerEndpointKind.UnixSocket)
            {
                server.ListenUnixSocket(endpoint.Address, listener => listener.Protocols = HttpProtocols.Http2);
            }
            else
            {
                server.ListenNamedPipe(endpoint.Address, listener => listener.Protocols = HttpProtocols.Http2);
            }
        });
        var snapshot = definition with
        {
            Providers = definition.Providers.Select(provider => provider with { Kinds = provider.Kinds.ToArray() }).ToArray(),
            VideoEnrichers = definition.VideoEnrichers?.OrderBy(enricher => enricher.Priority).ToArray(),
        };
        builder.Services.AddSingleton(snapshot);
        builder.Services.AddSingleton(new WorkerSession(token));
        builder.Services.AddGrpc(options => options.Interceptors.Add<WorkerAdmissionInterceptor>());
        await using var app = builder.Build();
        app.MapGrpcService<WorkerControlService>();
        if (snapshot.Providers.Count > 0) app.MapGrpcService<WorkerMetadataService>();
        if (snapshot.VideoEnrichers is { Count: > 0 }) app.MapGrpcService<WorkerVideoService>();
        await app.RunAsync(cancellationToken);
        return 0;
    }

    /// <summary>The exit code returned when the worker launch contract is invalid.</summary>
    private const int InvalidLaunchExitCode = 2;
    private const int MaxProviders = 50;

    /// <summary>Checks an author's worker definition before starting or reading a token.</summary>
    /// <param name="definition">The definition to check.</param>
    /// <exception cref="ArgumentException">The identity or advertised implementations are invalid.</exception>
    public static void Validate(WorkerDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (!PluginDescriptor.IsValidId(definition.PluginId) || !PluginDescriptor.IsValidVersion(definition.PluginVersion)
            || definition.Providers is null || definition.Providers.Count > MaxProviders
            || (definition.Providers.Count == 0 && definition.VideoEnrichers is not { Count: > 0 }))
        {
            throw new ArgumentException("A worker needs a valid identity and at least one implementation.", nameof(definition));
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var registration in definition.Providers)
        {
            if (registration?.Provider is null || registration.Kinds is null || registration.Kinds.Count == 0
                || !names.Add(registration.Provider.Name))
            {
                throw new ArgumentException("Provider names must be unique and kinds nonempty.", nameof(definition));
            }

            var info = Describe(registration);
            try { _ = MetadataMessages.FromMessage(info); }
            catch (FormatException) { throw new ArgumentException("A provider description does not satisfy the protocol.", nameof(definition)); }
            if (registration.Kinds.Any(kind => !registration.Provider.Supports(kind)))
            {
                throw new ArgumentException("A provider must support every advertised kind.", nameof(definition));
            }
        }

        if (definition.VideoEnrichers?.Any(enricher => enricher is null) == true)
        {
            throw new ArgumentException("An enricher cannot be null.", nameof(definition));
        }
    }

    internal static ProviderInfo Describe(WorkerMetadataProvider registration)
    {
        var provider = registration.Provider;
        var info = new ProviderInfo { Name = provider.Name, MediaType = MetadataMessages.ToMessage(provider.MediaType), Priority = provider.Priority };
        info.SupportedKinds.AddRange(registration.Kinds.Select(kind => kind.Value));
        return info;
    }
}
