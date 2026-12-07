// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using System.IO.Pipes;
using System.Net.Sockets;
using Grpc.Core;
using Grpc.Net.Client;

namespace Stratos.Plugin.Protocol.Conformance;

/// <summary>
/// One launch of a worker as a host does it (docs/plugins/protocol.md, "Launch"): a private folder with the socket (a
/// named pipe on Windows), a new launch token on standard input, then a gRPC channel to the endpoint.
/// </summary>
public sealed class WorkerProcess : IAsyncDisposable
{
    private static readonly TimeSpan _startTimeout = TimeSpan.FromSeconds(20);

    private readonly Process _process;
    private readonly string? _folder;

    private WorkerProcess(Process process, string? folder, WorkerEndpoint endpoint, string token, GrpcChannel channel)
    {
        _process = process;
        _folder = folder;
        Endpoint = endpoint;
        Token = token;
        Channel = channel;
    }

    /// <summary>Gets where the worker listens.</summary>
    public WorkerEndpoint Endpoint { get; }

    /// <summary>Gets the launch token.</summary>
    public string Token { get; }

    /// <summary>Gets the channel to the worker.</summary>
    public GrpcChannel Channel { get; }

    /// <summary>Gets a value indicating whether the worker's process has ended.</summary>
    public bool HasExited => _process.HasExited;

    /// <summary>Starts the worker and waits until it accepts connections.</summary>
    /// <param name="launch">How to start it.</param>
    /// <param name="cancellationToken">Token to cancel the start.</param>
    /// <returns>The running worker.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the worker ends or does not listen within 20 seconds.</exception>
    public static async Task<WorkerProcess> StartAsync(WorkerLaunch launch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(launch);
        string? folder = null;
        WorkerEndpoint endpoint;
        if (OperatingSystem.IsWindows())
        {
            endpoint = WorkerEndpoint.NamedPipe($"stratos-conformance-{Guid.NewGuid():N}");
        }
        else
        {
            // Short and private: socket paths are limited to about 100 bytes, and only this user may connect.
            folder = Directory.CreateTempSubdirectory("stc-").FullName;
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            endpoint = WorkerEndpoint.UnixSocket(Path.Combine(folder, "w.sock"));
        }

        var token = LaunchToken.Create();
        var start = new ProcessStartInfo(launch.FileName)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in launch.Arguments)
        {
            start.ArgumentList.Add(argument);
        }

        // A worker gets no secret of the host: an empty environment, a few harmless variables, and the endpoint.
        var inherited = start.Environment.Where(variable => WorkerProtocol.InheritedVariables.Contains(variable.Key, StringComparer.OrdinalIgnoreCase)).ToArray();
        start.Environment.Clear();
        foreach (var (name, value) in inherited)
        {
            start.Environment[name] = value;
        }

        start.Environment[WorkerProtocol.EndpointVariable] = endpoint.ToString();
        var process = Process.Start(start) ?? throw new InvalidOperationException($"{launch.FileName} did not start.");
        process.OutputDataReceived += (_, _) => { };
        process.ErrorDataReceived += (_, _) => { };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.StandardInput.WriteLineAsync(token.AsMemory(), cancellationToken).ConfigureAwait(false);
        process.StandardInput.Close();

        var channel = GrpcChannel.ForAddress("http://worker", new GrpcChannelOptions
        {
            MaxReceiveMessageSize = WorkerProtocol.MaxMessageBytes,
            HttpHandler = new SocketsHttpHandler { ConnectCallback = (_, cancel) => ConnectAsync(endpoint, cancel) },
        });
        var worker = new WorkerProcess(process, folder, endpoint, token, channel);
        await worker.WaitUntilListeningAsync(cancellationToken).ConfigureAwait(false);
        return worker;
    }

    /// <summary>Gets call options that carry the launch token, a deadline, and the cancellation token.</summary>
    /// <param name="cancellationToken">Token to cancel the call.</param>
    /// <param name="token">Another token to send instead, or <c>null</c> for the launch token; empty sends none.</param>
    /// <returns>The options.</returns>
    public CallOptions Call(CancellationToken cancellationToken, string? token = null)
    {
        var headers = new Metadata();
        var sent = token ?? Token;
        if (sent.Length > 0)
        {
            headers.Add(WorkerProtocol.AuthorizationKey, LaunchToken.ToAuthorization(sent));
        }

        return new CallOptions(headers, TimeProvider.System.GetUtcNow().UtcDateTime.AddSeconds(10), cancellationToken);
    }

    /// <summary>Waits for the worker's process to end.</summary>
    /// <param name="timeout">How long to wait.</param>
    /// <param name="cancellationToken">Token to cancel the wait.</param>
    /// <returns><c>true</c> when the process ended in time.</returns>
    public async Task<bool> WaitForExitAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            await _process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>Ends the worker if it still runs, and removes its folder.</summary>
    /// <returns>A task that completes when everything is cleaned up.</returns>
    public async ValueTask DisposeAsync()
    {
        Channel.Dispose();
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync().ConfigureAwait(false);
        }

        _process.Dispose();
        if (_folder is not null && Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static async ValueTask<Stream> ConnectAsync(WorkerEndpoint endpoint, CancellationToken cancellationToken)
    {
        if (endpoint.Kind == WorkerEndpointKind.NamedPipe)
        {
            var pipe = new NamedPipeClientStream(".", endpoint.Address, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await pipe.ConnectAsync(cancellationToken).ConfigureAwait(false);
                return pipe;
            }
            catch
            {
                await pipe.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(endpoint.Address), cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private async Task WaitUntilListeningAsync(CancellationToken cancellationToken)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < _startTimeout)
        {
            if (_process.HasExited)
            {
                throw new InvalidOperationException($"The worker ended at start with exit code {_process.ExitCode}.");
            }

            try
            {
                await using var probe = await ConnectAsync(Endpoint, cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (Exception failure) when (failure is SocketException or IOException or TimeoutException)
            {
                await Task.Delay(50, cancellationToken).ConfigureAwait(false);
            }
        }

        throw new InvalidOperationException("The worker did not listen on its endpoint within 20 seconds.");
    }
}
