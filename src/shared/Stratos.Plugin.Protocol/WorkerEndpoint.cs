// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Stratos.Plugin.Protocol;

/// <summary>
/// Where a worker listens, as the host passes it in <see cref="WorkerProtocol.EndpointVariable"/>:
/// <c>unix:/run/stratos/plugins/abc.sock</c> or <c>npipe:stratos-plugin-abc</c>.
/// </summary>
public sealed record WorkerEndpoint
{
    /// <summary>
    /// The longest socket path, in UTF-8 bytes: the smallest <c>sun_path</c> of the supported systems (macOS, 104)
    /// less its terminating zero.
    /// </summary>
    public const int MaxSocketPathBytes = 103;

    /// <summary>The longest pipe name, in characters.</summary>
    public const int MaxPipeNameLength = 200;

    private const string UnixPrefix = "unix:";
    private const string PipePrefix = "npipe:";

    private WorkerEndpoint(WorkerEndpointKind kind, string address)
    {
        Kind = kind;
        Address = address;
    }

    /// <summary>Gets how the worker is reached.</summary>
    public WorkerEndpointKind Kind { get; }

    /// <summary>Gets the socket path or the pipe name.</summary>
    public string Address { get; }

    /// <summary>Creates the endpoint of a Unix domain socket.</summary>
    /// <param name="path">The socket's absolute path.</param>
    /// <returns>The endpoint.</returns>
    /// <exception cref="ArgumentException">Thrown when the path is not absolute (a drive letter counts only on Windows), holds <c>..</c>, is too long, or holds a control character.</exception>
    public static WorkerEndpoint UnixSocket(string path) =>
        IsValidSocketPath(path)
            ? new(WorkerEndpointKind.UnixSocket, path)
            : throw new ArgumentException($"A socket path is absolute, at most {MaxSocketPathBytes} UTF-8 bytes, without control characters.", nameof(path));

    /// <summary>Creates the endpoint of a named pipe.</summary>
    /// <param name="name">The pipe's name, without <c>\\.\pipe\</c>.</param>
    /// <returns>The endpoint.</returns>
    /// <exception cref="ArgumentException">Thrown when the name is empty, too long, or not letters, digits, '.', '_' and '-'.</exception>
    public static WorkerEndpoint NamedPipe(string name) =>
        IsValidPipeName(name)
            ? new(WorkerEndpointKind.NamedPipe, name)
            : throw new ArgumentException($"A pipe name has 1 to {MaxPipeNameLength} ASCII letters, digits, '.', '_' or '-'.", nameof(name));

    /// <summary>Reads an endpoint in the form the host writes.</summary>
    /// <param name="text">The text, for example the value of <see cref="WorkerProtocol.EndpointVariable"/>.</param>
    /// <param name="endpoint">The endpoint, when the text is valid.</param>
    /// <returns><c>true</c> when the text is a valid endpoint.</returns>
    public static bool TryParse(string? text, [NotNullWhen(true)] out WorkerEndpoint? endpoint)
    {
        endpoint = text switch
        {
            not null when text.StartsWith(UnixPrefix, StringComparison.Ordinal) && IsValidSocketPath(text[UnixPrefix.Length..]) =>
                new(WorkerEndpointKind.UnixSocket, text[UnixPrefix.Length..]),
            not null when text.StartsWith(PipePrefix, StringComparison.Ordinal) && IsValidPipeName(text[PipePrefix.Length..]) =>
                new(WorkerEndpointKind.NamedPipe, text[PipePrefix.Length..]),
            _ => null,
        };
        return endpoint is not null;
    }

    /// <summary>Writes the endpoint in the form <see cref="TryParse"/> reads.</summary>
    /// <returns>The text.</returns>
    public override string ToString() => (Kind == WorkerEndpointKind.UnixSocket ? UnixPrefix : PipePrefix) + Address;

    private static bool IsValidSocketPath(string? path) =>
        path is { Length: > 0 }
        && (path.StartsWith('/') || (OperatingSystem.IsWindows() && path.Length > 2 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/'))
        && !path.Split('/', '\\').Contains("..")
        && Encoding.UTF8.GetByteCount(path) <= MaxSocketPathBytes
        && !path.Any(char.IsControl);

    private static bool IsValidPipeName(string? name) =>
        name is { Length: > 0 and <= MaxPipeNameLength } && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');
}
