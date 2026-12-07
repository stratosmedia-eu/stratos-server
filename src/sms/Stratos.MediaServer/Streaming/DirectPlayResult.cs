// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Streaming;
using Stratos.MediaServer.Status;

namespace Stratos.MediaServer.Streaming;

/// <summary>
/// Sends a <see cref="DirectPlayFile"/> with HTTP range requests (206, <c>Content-Range</c>, <c>Accept-Ranges: bytes</c>,
/// <c>HEAD</c> without a body): a local file through the web server's file sending, any other through its stream.
/// </summary>
/// <param name="file">The file; this result disposes it.</param>
/// <param name="itemId">The item, for the log.</param>
/// <param name="logger">The log.</param>
/// <param name="meter">Counts the bytes sent.</param>
internal sealed partial class DirectPlayResult(DirectPlayFile file, Guid itemId, ILogger logger, BandwidthMeter meter) : IResult
{
    /// <inheritdoc/>
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        await using (file)
        {
            var inner = file.PhysicalPath is { } path
                ? Results.File(path, file.ContentType, lastModified: file.LastModified, enableRangeProcessing: true)
                : Results.Stream(file.Stream!, file.ContentType, lastModified: file.LastModified, enableRangeProcessing: true);
            try
            {
                await inner.ExecuteAsync(httpContext);

                // Counted when the range is done: approximate, but sendfile stays in use (the body is not wrapped).
                if (httpContext.Response.ContentLength is > 0 and var sent)
                {
                    meter.RecordDirect(sent);
                }
            }
            catch (Exception exception) when (exception is OperationCanceledException or IOException && httpContext.RequestAborted.IsCancellationRequested)
            {
                // Players close the connection whenever they seek or stop; nothing went wrong.
            }
            catch (IOException exception)
            {
                // The root went away while the file was being read (D-11: an infrastructure failure, not a result).
                LogReadFailed(logger, itemId, exception);
                httpContext.Abort();
            }
        }
    }

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Reading the file of item {ItemId} for direct play failed; the connection was closed.")]
    private static partial void LogReadFailed(ILogger logger, Guid itemId, Exception exception);
}
