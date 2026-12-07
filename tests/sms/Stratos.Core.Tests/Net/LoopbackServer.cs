// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Stratos.Core.Tests.Net;

/// <summary>What <see cref="LoopbackServer"/> received.</summary>
/// <param name="Method">The request method.</param>
/// <param name="Path">The request target.</param>
/// <param name="Host">The <c>Host</c> header.</param>
/// <param name="Authorization">The <c>Authorization</c> header, or <c>null</c>.</param>
/// <param name="HeaderLines">Every header line as it arrived (<c>Name: value</c>).</param>
internal sealed record ServedRequest(string Method, string Path, string Host, string? Authorization, IReadOnlyList<string> HeaderLines);

/// <summary>
/// A small HTTP server on the loopback interface, optionally with TLS (a throw-away certificate).
/// Every answer closes the connection, so each request makes the client connect again.
/// </summary>
internal sealed class LoopbackServer : IDisposable
{
    private static readonly Lazy<X509Certificate2> Certificate = new(CreateCertificate);

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly bool _tls;
    private readonly Func<ServedRequest, string> _respond;
    private readonly ConcurrentQueue<ServedRequest> _requests = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;
    private int _connections;

    public LoopbackServer(Func<ServedRequest, string> respond, bool tls = false)
    {
        _respond = respond;
        _tls = tls;
        _listener.Start();
        _loop = Task.Run(AcceptLoopAsync);
    }

    /// <summary>Gets the thumbprint of the certificate every TLS server of this class presents.</summary>
    public static string CertificateThumbprint => Certificate.Value.GetCertHashString();

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public IReadOnlyList<ServedRequest> Requests => [.. _requests];

    /// <summary>Builds a raw HTTP answer that closes the connection.</summary>
    public static string Reply(int status, string? location = null) =>
        $"HTTP/1.1 {status} X\r\nContent-Length: 2\r\nConnection: close\r\n"
        + (location is null ? string.Empty : $"Location: {location}\r\n")
        + "\r\nok";

    /// <summary>Gets how many TCP connections were accepted, whether or not a request followed.</summary>
    public int Connections => Volatile.Read(ref _connections);

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        try
        {
            _loop.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // The loop ends with an exception when the listener stops.
        }

        _stop.Dispose();
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=stratos-test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var self = request.CreateSelfSigned(new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2100, 1, 1, 0, 0, 0, TimeSpan.Zero));
        return X509CertificateLoader.LoadPkcs12(self.Export(X509ContentType.Pfx), null);
    }

    private async Task AcceptLoopAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
                Interlocked.Increment(ref _connections);
                _ = Task.Run(() => ServeAsync(client));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
        {
            // Stopped.
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                Stream stream = client.GetStream();
                if (_tls)
                {
                    var ssl = new SslStream(stream);
                    await ssl.AuthenticateAsServerAsync(Certificate.Value).ConfigureAwait(false);
                    stream = ssl;
                }

                using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                var requestLine = await reader.ReadLineAsync().ConfigureAwait(false);
                string? host = null;
                string? authorization = null;
                var lines = new List<string>();
                while (await reader.ReadLineAsync().ConfigureAwait(false) is { Length: > 0 } line)
                {
                    lines.Add(line);
                    if (line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))
                    {
                        host = line[5..].Trim();
                    }
                    else if (line.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase))
                    {
                        authorization = line[14..].Trim();
                    }
                }

                var parts = requestLine?.Split(' ') ?? [string.Empty, string.Empty];
                var served = new ServedRequest(parts[0], parts[1], host ?? string.Empty, authorization, lines);
                _requests.Enqueue(served);
                var answer = Encoding.ASCII.GetBytes(_respond(served));
                await stream.WriteAsync(answer).ConfigureAwait(false);
                await stream.FlushAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or System.Security.Authentication.AuthenticationException or ObjectDisposedException)
            {
                // The client went away or refused the certificate; the test sees that on its side.
            }
        }
    }
}
