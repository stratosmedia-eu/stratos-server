// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Diagnostics;
using Stratos.Core.Results;

namespace Stratos.MediaServer.Http;

/// <summary>
/// The last line of defence: logs an unhandled exception and answers with a 500 Problem Details body that
/// carries the trace id and nothing else (no message, no stack trace).
/// </summary>
/// <param name="logger">The logger; this is the boundary where exceptions are logged.</param>
internal sealed partial class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    /// <summary>The non-standard status code for a request the client abandoned (nginx convention).</summary>
    private const int ClientClosedRequest = 499;

    /// <inheritdoc/>
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);

        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            httpContext.Response.StatusCode = ClientClosedRequest;
            return true;
        }

        if (exception is BadHttpRequestException badRequest)
        {
            // A body that is not valid JSON, a missing parameter: the client's mistake, not a server fault.
            LogBadRequest(badRequest, httpContext.Request.Method, httpContext.Request.Path);
            await new ProblemResult(
                badRequest.StatusCode,
                ProblemTypeMap.Validation,
                ErrorKind.Validation.ToTitle(),
                "The request could not be read.").ExecuteAsync(httpContext).ConfigureAwait(false);
            return true;
        }

        LogUnhandled(exception, httpContext.Request.Method, httpContext.Request.Path, ProblemResult.GetTraceId(httpContext));
        await ProblemResult.From(Error.Unexpected("server.unexpected", "The server could not complete the request.")).ExecuteAsync(httpContext).ConfigureAwait(false);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception in {Method} {Path} (trace {TraceId})")]
    private partial void LogUnhandled(Exception exception, string method, PathString path, string traceId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Unreadable request {Method} {Path}")]
    private partial void LogBadRequest(Exception exception, string method, PathString path);
}
