// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stratos.Plugin.Protocol;
using Stratos.Plugin.Protocol.SampleWorker;

// A worker starts like this: the endpoint from the environment, the launch token from standard input (one line), then
// it listens and answers only calls that carry that token. Anything wrong at start: exit code 2, the reason on stderr.
if (!WorkerEndpoint.TryParse(Environment.GetEnvironmentVariable(WorkerProtocol.EndpointVariable), out var endpoint))
{
    await Console.Error.WriteLineAsync($"{WorkerProtocol.EndpointVariable} is not a valid endpoint.");
    return 2;
}

var token = await Console.In.ReadLineAsync();
if (!LaunchToken.IsWellFormed(token))
{
    await Console.Error.WriteLineAsync("The first line of standard input is not a launch token.");
    return 2;
}

var builder = WebApplication.CreateSlimBuilder(args);
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(kestrel =>
{
    if (endpoint.Kind == WorkerEndpointKind.UnixSocket)
    {
        kestrel.ListenUnixSocket(endpoint.Address, listen => listen.Protocols = HttpProtocols.Http2);
    }
    else
    {
        kestrel.ListenNamedPipe(endpoint.Address, listen => listen.Protocols = HttpProtocols.Http2);
    }
});
builder.Services.AddSingleton(new WorkerSession(token));
builder.Services.AddGrpc(grpc => grpc.Interceptors.Add<SessionInterceptor>());

var app = builder.Build();
app.MapGrpcService<SampleWorkerService>();
app.MapGrpcService<SampleMetadataService>();
await app.RunAsync();
return 0;
