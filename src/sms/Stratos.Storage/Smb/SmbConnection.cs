// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using SMBLibrary;
using SMBLibrary.Client;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using FileAttributes = SMBLibrary.FileAttributes;

namespace Stratos.Storage.Smb;

/// <summary>
/// One logged-on connection to one share. <b>One request at a time</b>: the SMB client underneath is not
/// safe for concurrent requests (spike NSRC-01), so whoever holds the connection is its only user.
/// </summary>
/// <remarks>
/// Every method blocks until the server answers or the response timeout passes. A connection that fails
/// in a way that leaves its state unknown marks itself <see cref="IsBroken"/> and throws
/// <see cref="SmbConnectionLostException"/>; the pool then drops it.
/// </remarks>
internal sealed partial class SmbConnection : IDisposable
{
    private const ShareAccess ShareEverything = ShareAccess.Read | ShareAccess.Write | ShareAccess.Delete;

    private static readonly Error _notSmb2 = StorageErrors.Offline("The server did not accept an SMB2 or SMB3 connection. SMB1 is not supported.");
    private static readonly Error _shareMissing = StorageErrors.Offline("The share does not exist on the server.");

    private readonly SmbClient _client;
    private readonly ISMBFileStore _store;

    private SmbConnection(SmbShareKey key, SmbClient client, ISMBFileStore store)
    {
        Key = key;
        _client = client;
        _store = store;
    }

    /// <summary>The ways to log on, in the order they are tried.</summary>
    private enum Logon
    {
        /// <summary>With the user name and password of the root.</summary>
        User,

        /// <summary>Without a user: what Samba and NAS systems map to their guest account.</summary>
        Anonymous,

        /// <summary>As the user <c>guest</c> without a password: what a Windows server with the Guest account expects.</summary>
        GuestUser,
    }

    /// <summary>Gets the share and logon this connection belongs to.</summary>
    public SmbShareKey Key { get; }

    /// <summary>Gets a value indicating whether the connection must not be used again.</summary>
    public bool IsBroken { get; private set; }

    /// <summary>Gets or sets a value indicating whether the connection has not been returned to its pool since it was opened.</summary>
    public bool IsNew { get; set; } = true;

    /// <summary>Gets or sets when the connection was returned to its pool, as a timestamp of the pool's clock.</summary>
    public long IdleSince { get; set; }

    /// <summary>Gets the largest number of bytes one read may ask for.</summary>
    public int MaxReadSize => (int)Math.Min(_store.MaxReadSize, int.MaxValue);

    /// <summary>Connects to a server that is known to accept TCP connections, logs on, and connects to the share.</summary>
    /// <param name="address">The address of the server.</param>
    /// <param name="key">The share and the credentials. Without credentials, guest access is tried.</param>
    /// <param name="options">The timeouts.</param>
    /// <returns>
    /// The connection, or <see cref="StorageErrors.Offline(string)"/> or <see cref="StorageErrors.CredentialsRejected"/>.
    /// </returns>
    public static Result<SmbConnection> Open(IPAddress address, SmbShareKey key, SmbStorageOptions options)
    {
        if (key.Credentials is not null)
        {
            return Open(address, key, options, Logon.User);
        }

        // Guest access is the regular case for a home NAS: first without a user, then as the user "guest".
        var anonymous = Open(address, key, options, Logon.Anonymous);
        if (anonymous.IsSuccess)
        {
            return anonymous;
        }

        // A server that does not speak SMB2, or has no such share, will not answer the second way differently.
        if (anonymous.Error == _notSmb2 || anonymous.Error == _shareMissing)
        {
            return anonymous;
        }

        var guest = Open(address, key, options, Logon.GuestUser);
        if (guest.IsSuccess)
        {
            return guest;
        }

        // When either way got as far as being refused, the share wants credentials. Otherwise: why the server could not be reached.
        return anonymous.Error == StorageErrors.CredentialsRejected || guest.Error == StorageErrors.CredentialsRejected
            ? StorageErrors.CredentialsRejected
            : anonymous.Error;
    }

    /// <summary>Opens a file or folder that exists.</summary>
    /// <param name="path">The path below the share, with backslashes.</param>
    /// <param name="access">What the handle is for.</param>
    /// <param name="options">Whether the path must be a folder or must be a file.</param>
    /// <param name="handle">The handle on success.</param>
    /// <returns>The status of the server.</returns>
    /// <exception cref="SmbConnectionLostException">Thrown when the connection ended or timed out.</exception>
    public NTStatus OpenHandle(string path, AccessMask access, CreateOptions options, out object? handle)
    {
        var attributes = options.HasFlag(CreateOptions.FILE_DIRECTORY_FILE) ? FileAttributes.Directory : FileAttributes.Normal;
        try
        {
            return Check(_store.CreateFile(out handle, out _, path, access, attributes, ShareEverything, CreateDisposition.FILE_OPEN, options, null));
        }
        catch (Exception exception) when (IsLost(exception))
        {
            throw Lost(exception);
        }
    }

    /// <summary>Lists everything in an open folder.</summary>
    /// <param name="handle">The handle of the folder.</param>
    /// <param name="entries">The entries, <c>.</c> and <c>..</c> included.</param>
    /// <returns><see cref="NTStatus.STATUS_NO_MORE_FILES"/> when the list is complete; otherwise the status of the server.</returns>
    /// <exception cref="SmbConnectionLostException">Thrown when the connection ended or timed out.</exception>
    public NTStatus QueryDirectory(object handle, out IReadOnlyList<FileDirectoryInformation> entries)
    {
        try
        {
            var status = Check(_store.QueryDirectory(out var list, handle, "*", FileInformationClass.FileDirectoryInformation));
            entries = list is null ? [] : [.. list.OfType<FileDirectoryInformation>()];
            return status;
        }
        catch (Exception exception) when (IsLost(exception))
        {
            throw Lost(exception);
        }
    }

    /// <summary>Reads size, kind, and times of an open file or folder.</summary>
    /// <param name="handle">The handle.</param>
    /// <param name="information">The information on success.</param>
    /// <returns>The status of the server.</returns>
    /// <exception cref="SmbConnectionLostException">Thrown when the connection ended or timed out.</exception>
    public NTStatus QueryInformation(object handle, out FileNetworkOpenInformation? information)
    {
        try
        {
            var status = Check(_store.GetFileInformation(out var result, handle, FileInformationClass.FileNetworkOpenInformation));
            information = result as FileNetworkOpenInformation;
            return status;
        }
        catch (Exception exception) when (IsLost(exception))
        {
            throw Lost(exception);
        }
    }

    /// <summary>Asks the server to answer when something below an open folder changes (SMB2 CHANGE_NOTIFY, NSRC-06).</summary>
    /// <param name="handle">The handle of the folder.</param>
    /// <param name="onCompleted">Called once, on a thread of the SMB client, when the server answers or the request is canceled.</param>
    /// <param name="request">The pending request on <see cref="NTStatus.STATUS_PENDING"/>; hand it to <see cref="CancelNotify"/>.</param>
    /// <returns><see cref="NTStatus.STATUS_PENDING"/> when the server accepted the request; otherwise the status of the server.</returns>
    /// <exception cref="SmbConnectionLostException">Thrown when the connection ended or timed out.</exception>
    public NTStatus NotifyChange(object handle, OnNotifyChangeCompleted onCompleted, out object? request)
    {
        const NotifyChangeFilter Filter = NotifyChangeFilter.FileName | NotifyChangeFilter.DirName | NotifyChangeFilter.LastWrite | NotifyChangeFilter.Size;
        try
        {
            return Check(_store.NotifyChange(out request, handle, Filter, true, 64 * 1024, onCompleted, null));
        }
        catch (Exception exception) when (IsLost(exception))
        {
            throw Lost(exception);
        }
    }

    /// <summary>Cancels a pending change notification; its callback then gets <see cref="NTStatus.STATUS_CANCELLED"/>.</summary>
    /// <param name="request">The request from <see cref="NotifyChange"/>.</param>
    public void CancelNotify(object request)
    {
        try
        {
            _store.Cancel(request);
        }
        catch (Exception exception) when (IsLost(exception))
        {
            IsBroken = true;
        }
    }

    /// <summary>Reads a range of an open file.</summary>
    /// <param name="handle">The handle of the file.</param>
    /// <param name="offset">Where the range starts.</param>
    /// <param name="count">How many bytes to read, at most <see cref="MaxReadSize"/>.</param>
    /// <returns>The bytes, fewer than asked for at the end of the file, none behind it.</returns>
    /// <exception cref="SmbConnectionLostException">Thrown when the connection ended or timed out.</exception>
    /// <exception cref="IOException">Thrown when the server refuses the read.</exception>
    public byte[] Read(object handle, long offset, int count)
    {
        try
        {
            var status = Check(_store.ReadFile(out var data, handle, offset, count));
            return status switch
            {
                NTStatus.STATUS_SUCCESS => data ?? [],
                NTStatus.STATUS_END_OF_FILE => [],
                _ => throw new IOException($"The SMB server refused to read the file ({status})."),
            };
        }
        catch (Exception exception) when (IsLost(exception))
        {
            throw Lost(exception);
        }
    }

    /// <summary>Marks the connection as not to be used again, so the pool closes it when it comes back.</summary>
    public void Abandon() => IsBroken = true;

    /// <summary>Closes a handle. Does nothing on a broken connection: the server closes its handles with it.</summary>
    /// <param name="handle">The handle to close.</param>
    public void Close(object handle)
    {
        if (IsBroken)
        {
            return;
        }

        try
        {
            Check(_store.CloseFile(handle));
        }
        catch (Exception exception) when (IsLost(exception) || exception is SmbConnectionLostException)
        {
            IsBroken = true;
        }
    }

    /// <summary>Ends the connection. The server releases the session and its handles when the socket closes.</summary>
    public void Dispose()
    {
        IsBroken = true;
        try
        {
            _client.Disconnect();
        }
        catch (Exception exception) when (IsLost(exception))
        {
            // Already gone.
        }
    }

    private static Result<SmbConnection> Open(IPAddress address, SmbShareKey key, SmbStorageOptions options, Logon logon)
    {
        var client = new SmbClient((int)options.ResponseTimeout.TotalMilliseconds);
        var keep = false;
        try
        {
            // SMB2Client offers the dialects 2.0.2 to 3.1.1 and never SMB1 (D-11).
            if (!client.Connect(address, key.Port))
            {
                return _notSmb2;
            }

            var status = logon switch
            {
                Logon.User => client.Login(key.Credentials!.Domain ?? string.Empty, key.Credentials.UserName, key.Credentials.Password),
                Logon.Anonymous => client.Login(new AnonymousAuthenticationClient()),
                _ => client.Login(string.Empty, "guest", string.Empty),
            };
            if (status != NTStatus.STATUS_SUCCESS)
            {
                return IsLogonRefusal(status)
                    ? StorageErrors.CredentialsRejected
                    : StorageErrors.Offline($"The server refused the logon ({status}).");
            }

            var store = client.TreeConnect(key.Share, out status);
            switch (status)
            {
                case NTStatus.STATUS_SUCCESS:
                    keep = true;
                    return new SmbConnection(key, client, store);
                case NTStatus.STATUS_ACCESS_DENIED:
                    return StorageErrors.CredentialsRejected;
                case NTStatus.STATUS_BAD_NETWORK_NAME:
                    return _shareMissing;
                default:
                    return StorageErrors.Offline($"The server refused the share ({status}).");
            }
        }
        catch (Exception exception) when (IsLost(exception))
        {
            return StorageErrors.Offline("The connection to the server ended during the logon.");
        }
        finally
        {
            if (!keep)
            {
                client.Disconnect();
            }
        }
    }

    private static bool IsLogonRefusal(NTStatus status) => status is
        NTStatus.STATUS_LOGON_FAILURE
        or NTStatus.STATUS_WRONG_PASSWORD
        or NTStatus.STATUS_ACCESS_DENIED
        or NTStatus.STATUS_ACCOUNT_RESTRICTION
        or NTStatus.STATUS_ACCOUNT_DISABLED
        or NTStatus.STATUS_ACCOUNT_LOCKED_OUT
        or NTStatus.STATUS_ACCOUNT_EXPIRED
        or NTStatus.STATUS_PASSWORD_EXPIRED
        or NTStatus.STATUS_PASSWORD_MUST_CHANGE
        or NTStatus.STATUS_INVALID_LOGON_HOURS
        or NTStatus.STATUS_INVALID_WORKSTATION
        or NTStatus.STATUS_LOGON_TYPE_NOT_GRANTED;

    /// <summary>
    /// The errors the SMB client throws when the socket is gone, or when its protocol state is no longer usable: SMBLibrary
    /// throws a plain <see cref="Exception"/> for those (for example "Not enough credits" once the server granted no more
    /// SMB2 credits on the connection), and the connection must then be closed, never handed out again (GAPS #87).
    /// </summary>
    /// <param name="exception">The exception the SMB client threw.</param>
    /// <returns><see langword="true"/> when the connection cannot be used any more.</returns>
    internal static bool IsLost(Exception exception) =>
        exception is InvalidOperationException or SocketException or ObjectDisposedException
        || (exception is IOException && exception is not SmbConnectionLostException)
        || exception.GetType() == typeof(Exception);

    private SmbConnectionLostException Lost(Exception exception)
    {
        IsBroken = true;
        return new SmbConnectionLostException("The connection to the SMB server ended.", exception);
    }

    /// <summary>Passes a status on, unless it says that the connection itself is no longer usable.</summary>
    private NTStatus Check(NTStatus status)
    {
        // A timed-out request may still be answered later, so nothing can be said about the state of the connection.
        if (status is NTStatus.STATUS_INVALID_SMB
            or NTStatus.STATUS_IO_TIMEOUT
            or NTStatus.STATUS_USER_SESSION_DELETED
            or NTStatus.STATUS_NETWORK_NAME_DELETED
            or NTStatus.STATUS_SMB_BAD_TID)
        {
            IsBroken = true;
            throw new SmbConnectionLostException(
                status == NTStatus.STATUS_IO_TIMEOUT ? "The SMB server did not answer in time." : $"The SMB server ended the session ({status}).");
        }

        return status;
    }

    /// <summary>The SMB2/3 client with the one thing it keeps to itself: a port other than 445.</summary>
    private sealed class SmbClient(int responseTimeoutInMilliseconds)
        : SMB2Client(responseTimeoutInMilliseconds, enableSMB311Support: true)
    {
        public bool Connect(IPAddress address, int port) => Connect(address, SMBTransportType.DirectTCPTransport, port);
    }
}
