// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using SMBLibrary;
using System.Globalization;
using System.Text;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;
using Stratos.Storage.Smb;
using Stratos.Storage.Tests.Contracts;

[assembly: AssemblyFixture(typeof(Stratos.Storage.Tests.Smb.SambaFixture))]

namespace Stratos.Storage.Tests.Smb;

/// <summary>
/// One Samba server in a container for all SMB tests of this assembly, holding <see cref="SeededTree"/>
/// behind three read-only shares: <c>guest</c> (no logon needed), <c>private</c> (user and password), and
/// <c>encrypted</c> (user and password, SMB3 encryption required).
/// </summary>
/// <remarks>
/// <para>
/// The server keeps Samba's defaults, in particular <c>map to guest = Never</c>: guest access then only
/// works with a real anonymous logon, which is the harder case (spike NSRC-01).
/// </para>
/// <para>
/// Without Docker the tests that need the server are skipped with a message. In CI (<c>CI=true</c>) a
/// missing Docker daemon fails the run instead, so these tests can never be skipped silently there.
/// </para>
/// </remarks>
public sealed class SambaFixture : IAsyncLifetime
{
    /// <summary>The image Samba is installed into when the container starts.</summary>
    public const string Image = "alpine:3.22";

    /// <summary>The user of the <c>private</c> and <c>encrypted</c> shares.</summary>
    public const string UserName = "stratos";

    /// <summary>The share reserved for tests that ask Samba to drop its clients.</summary>
    public const string ReconnectShare = "reconnect";

    private const int SmbPort = 445;

    private const string Configuration = """
        [global]
          server role = standalone server
          map to guest = Never
          load printers = no
          disable spoolss = yes
          log level = 1
        [guest]
          path = /srv/media
          guest ok = yes
          read only = yes
        [private]
          path = /srv/media
          valid users = stratos
          read only = yes
        [scratch]
          path = /srv/scratch
          valid users = stratos
          read only = no
        [reconnect]
          path = /srv/reconnect
          valid users = stratos
          read only = no
        [encrypted]
          path = /srv/media
          valid users = stratos
          read only = yes
          server smb encrypt = required

        """;

    private IContainer? _container;
    private string _unavailableReason = "The Samba test server did not start.";

    /// <summary>Gets the password of <see cref="UserName"/>, made up for this run.</summary>
    public string Password { get; } = Guid.NewGuid().ToString("N");

    /// <summary>Gets the provider all SMB container tests share, as the server shares one provider.</summary>
    public SmbStorageProvider Provider { get; } = new(new SmbStorageOptions(), TimeProvider.System);

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        try
        {
            var builder = new ContainerBuilder(Image)
                .WithPortBinding(SmbPort, assignRandomHostPort: true)
                .WithEnvironment("STRATOS_SMB_PASSWORD", Password)
                .WithResourceMapping(Encoding.UTF8.GetBytes(Configuration.ReplaceLineEndings("\n")), "/etc/stratos/smb.conf")
                .WithResourceMapping(Encoding.UTF8.GetBytes(CreateStartScript()), "/start.sh")
                .WithEntrypoint("/bin/sh", "/start.sh")
                .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(SmbPort));

            // File content goes in under plain names; the start script moves each file to its real (Unicode) name.
            var index = 0;
            foreach (var path in SeededTree.Files.Where(file => file.Value > 0).Select(file => file.Key))
            {
                builder = builder.WithResourceMapping(SeededTree.GetContent(path), string.Create(CultureInfo.InvariantCulture, $"/seed/{index++}.bin"));
            }

            _container = builder.Build();
            await _container.StartAsync();
        }
        catch (DockerUnavailableException) when (!IsCi())
        {
            _container = null;
            _unavailableReason = "Needs Docker (Testcontainers) for a Samba server; this machine has none. CI runs these tests.";
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Provider.Dispose();
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    /// <summary>Creates a root on one of the server's shares. Skips the calling test when the server is not available.</summary>
    /// <param name="share">The share, optionally followed by a folder: <c>guest</c>, <c>private/movies</c>.</param>
    /// <param name="credentials">The credentials, or <c>null</c> for guest access.</param>
    /// <returns>The root.</returns>
    public StorageRoot GetRoot(string share, StorageCredentials? credentials = null)
    {
        Assert.SkipWhen(_container is null, _unavailableReason);
        return new(StorageKind.Smb, $"smb://{_container!.Hostname}:{_container.GetMappedPublicPort(SmbPort)}/{share}", credentials);
    }

    /// <summary>Creates the credentials of the server's user.</summary>
    /// <returns>The credentials for the <c>private</c> and <c>encrypted</c> shares.</returns>
    public StorageCredentials GetCredentials() => new(UserName, Password);

    /// <summary>
    /// Makes the server drop every client connection to a share, as a NAS does when it restarts its SMB
    /// service. Skips the calling test when the server is not available.
    /// </summary>
    /// <param name="share">The name of the share.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the server has been told.</returns>
    public async Task CloseConnectionsAsync(string share, CancellationToken cancellationToken)
    {
        Assert.SkipWhen(_container is null, _unavailableReason);
        var result = await _container!.ExecAsync(["smbcontrol", "-s", "/etc/stratos/smb.conf", "smbd", "close-share", share], cancellationToken);
        Assert.True(result.ExitCode == 0, $"smbcontrol failed: {result.Stderr}");

        // The message is delivered to the server's processes asynchronously.
        await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
    }

    /// <summary>
    /// Creates an empty file on the <c>scratch</c> share through SMB, the way a PC copying a file to the NAS does (Samba then tells
    /// every client that watches the share, also for a folder below it; a change made on the server's own disk is only seen by
    /// a watch on the folder itself). Skips the calling test when the server is not available.
    /// </summary>
    /// <param name="path">The path below the share, with '/'; the folders on the way are created.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the file exists.</returns>
    public Task CreateFileOnScratchAsync(string path, CancellationToken cancellationToken)
    {
        var root = GetRoot("scratch", GetCredentials());
        var location = Storage.Smb.SmbLocation.TryParse(root.Location)!;
        return Task.Run(
            () =>
            {
                var client = new WritingClient();
                try
                {
                    Assert.True(client.Connect(System.Net.Dns.GetHostAddresses(location.Host)[0], location.Port), "connect");
                    Assert.Equal(NTStatus.STATUS_SUCCESS, client.Login(string.Empty, UserName, Password));
                    var store = client.TreeConnect("scratch", out var status);
                    Assert.Equal(NTStatus.STATUS_SUCCESS, status);
                    var parts = path.Split('/');
                    var current = string.Empty;
                    for (var i = 0; i < parts.Length; i++)
                    {
                        current = current.Length == 0 ? parts[i] : current + "\\" + parts[i];
                        var isFile = i == parts.Length - 1;
                        status = store.CreateFile(
                            out var handle,
                            out _,
                            current,
                            AccessMask.GENERIC_WRITE | AccessMask.SYNCHRONIZE,
                            isFile ? SMBLibrary.FileAttributes.Normal : SMBLibrary.FileAttributes.Directory,
                            // Shared like any other client: the watch under test keeps the watched folder open.
                            ShareAccess.Read | ShareAccess.Write | ShareAccess.Delete,
                            CreateDisposition.FILE_OPEN_IF,
                            isFile ? CreateOptions.FILE_NON_DIRECTORY_FILE : CreateOptions.FILE_DIRECTORY_FILE,
                            null);
                        Assert.Equal(NTStatus.STATUS_SUCCESS, status);
                        store.CloseFile(handle);
                    }
                }
                finally
                {
                    client.Disconnect();
                }
            },
            cancellationToken);
    }

    /// <summary>
    /// Opens a file of the <c>scratch</c> share the way a program that allows no sharing does, so a write over it meets a
    /// sharing violation. Skips the calling test when the server is not available.
    /// </summary>
    /// <param name="path">The path below the share, with '/'; the file is created when it is not there.</param>
    /// <returns>The hold; disposing it lets go of the file.</returns>
    public IDisposable HoldFileOnScratch(string path)
    {
        var root = GetRoot("scratch", GetCredentials());
        var location = Storage.Smb.SmbLocation.TryParse(root.Location)!;
        var client = new WritingClient();
        Assert.True(client.Connect(System.Net.Dns.GetHostAddresses(location.Host)[0], location.Port), "connect");
        Assert.Equal(NTStatus.STATUS_SUCCESS, client.Login(string.Empty, UserName, Password));
        var store = client.TreeConnect("scratch", out var status);
        Assert.Equal(NTStatus.STATUS_SUCCESS, status);
        status = store.CreateFile(
            out var handle, out _, path.Replace('/', '\\'), AccessMask.GENERIC_READ | AccessMask.SYNCHRONIZE, SMBLibrary.FileAttributes.Normal, ShareAccess.None,
            CreateDisposition.FILE_OPEN_IF, CreateOptions.FILE_NON_DIRECTORY_FILE, null);
        Assert.Equal(NTStatus.STATUS_SUCCESS, status);
        return new Hold(client, store, handle);
    }

    private sealed class Hold(WritingClient client, SMBLibrary.INTFileStore store, object handle) : IDisposable
    {
        public void Dispose()
        {
            store.CloseFile(handle);
            client.Disconnect();
        }
    }

    private sealed class WritingClient : SMBLibrary.Client.SMB2Client
    {
        public bool Connect(System.Net.IPAddress address, int port) => Connect(address, SMBLibrary.SMBTransportType.DirectTCPTransport, port);
    }

    /// <summary>Skips the calling test when the server is not available.</summary>
    public void SkipWhenUnavailable() => Assert.SkipWhen(_container is null, _unavailableReason);

    private static string CreateStartScript()
    {
        var script = new StringBuilder("#!/bin/sh\nset -e\napk add --no-cache samba >/dev/null\n");
        foreach (var directory in SeededTree.Directories)
        {
            script.Append(CultureInfo.InvariantCulture, $"mkdir -p '/srv/media/{directory}'\n");
        }

        var index = 0;
        foreach (var (path, size) in SeededTree.Files)
        {
            script.Append(size > 0
                ? string.Create(CultureInfo.InvariantCulture, $"mv /seed/{index++}.bin '/srv/media/{path}'\n")
                : string.Create(CultureInfo.InvariantCulture, $": > '/srv/media/{path}'\n"));
        }

        script.Append("chmod -R a+rX /srv/media\n");
        script.Append(CultureInfo.InvariantCulture, $"adduser -D -H {UserName}\n");
        script.Append(CultureInfo.InvariantCulture, $"printf '%s\\n%s\\n' \"$STRATOS_SMB_PASSWORD\" \"$STRATOS_SMB_PASSWORD\" | smbpasswd -a -s {UserName}\n");
        script.Append(CultureInfo.InvariantCulture, $"mkdir -p /srv/scratch /srv/reconnect && chown {UserName} /srv/scratch /srv/reconnect\n");
        script.Append("exec smbd --foreground --no-process-group --debug-stdout -s /etc/stratos/smb.conf\n");
        return script.ToString();
    }

    private static bool IsCi() =>
        string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
}
