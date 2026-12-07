// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Grpc.Core;
using Grpc.Core.Interceptors;

namespace Stratos.Plugin.Protocol.SampleWorker;

/// <summary>Applies <see cref="WorkerSession.Admit"/> to every call before it reaches a service.</summary>
/// <param name="session">The session of this launch.</param>
internal sealed class SessionInterceptor(WorkerSession session) : Interceptor
{
    /// <inheritdoc/>
    public override Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request, ServerCallContext context, UnaryServerMethod<TRequest, TResponse> continuation)
    {
        Admit(context);
        return continuation(request, context);
    }

    /// <inheritdoc/>
    public override Task<TResponse> ClientStreamingServerHandler<TRequest, TResponse>(
        IAsyncStreamReader<TRequest> requestStream, ServerCallContext context, ClientStreamingServerMethod<TRequest, TResponse> continuation)
    {
        Admit(context);
        return continuation(requestStream, context);
    }

    /// <inheritdoc/>
    public override Task ServerStreamingServerHandler<TRequest, TResponse>(
        TRequest request, IServerStreamWriter<TResponse> responseStream, ServerCallContext context, ServerStreamingServerMethod<TRequest, TResponse> continuation)
    {
        Admit(context);
        return continuation(request, responseStream, context);
    }

    /// <inheritdoc/>
    public override Task DuplexStreamingServerHandler<TRequest, TResponse>(
        IAsyncStreamReader<TRequest> requestStream, IServerStreamWriter<TResponse> responseStream, ServerCallContext context, DuplexStreamingServerMethod<TRequest, TResponse> continuation)
    {
        Admit(context);
        return continuation(requestStream, responseStream, context);
    }

    // Every kind of call passes the same check, so a streaming call added later cannot slip past it.
    private void Admit(ServerCallContext context)
    {
        if (session.Admit(context.Method, context.RequestHeaders.GetValue(WorkerProtocol.AuthorizationKey)) is { } code)
        {
            throw new RpcException(new Status(code, "Refused by the worker session."));
        }
    }
}
