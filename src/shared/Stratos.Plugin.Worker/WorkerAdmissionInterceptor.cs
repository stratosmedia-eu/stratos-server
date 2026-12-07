// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Grpc.Core;
using Grpc.Core.Interceptors;
using Stratos.Plugin.Protocol;

namespace Stratos.Plugin.Worker;

// The SDK delegates every admission decision to the existing protocol, without defining another token scheme.
internal sealed class WorkerAdmissionInterceptor(WorkerSession session) : Interceptor
{
    /// <inheritdoc/>
    public override Task<TResponse> UnaryServerHandler<TRequest, TResponse>(TRequest request, ServerCallContext context, UnaryServerMethod<TRequest, TResponse> continuation)
    {
        Admit(context);
        return continuation(request, context);
    }
    /// <inheritdoc/>
    public override Task<TResponse> ClientStreamingServerHandler<TRequest, TResponse>(IAsyncStreamReader<TRequest> request, ServerCallContext context, ClientStreamingServerMethod<TRequest, TResponse> continuation)
    {
        Admit(context);
        return continuation(request, context);
    }
    /// <inheritdoc/>
    public override Task ServerStreamingServerHandler<TRequest, TResponse>(TRequest request, IServerStreamWriter<TResponse> response, ServerCallContext context, ServerStreamingServerMethod<TRequest, TResponse> continuation)
    {
        Admit(context);
        return continuation(request, response, context);
    }
    /// <inheritdoc/>
    public override Task DuplexStreamingServerHandler<TRequest, TResponse>(IAsyncStreamReader<TRequest> request, IServerStreamWriter<TResponse> response, ServerCallContext context, DuplexStreamingServerMethod<TRequest, TResponse> continuation)
    {
        Admit(context);
        return continuation(request, response, context);
    }
    private void Admit(ServerCallContext context)
    {
        if (session.Admit(context.Method, context.RequestHeaders.GetValue(WorkerProtocol.AuthorizationKey)) is { } status)
        {
            throw new RpcException(new Status(status, "Worker protocol admission refused the call."));
        }
    }
}
