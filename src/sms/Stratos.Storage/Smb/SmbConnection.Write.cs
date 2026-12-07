// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using SMBLibrary;
using FileAttributes = SMBLibrary.FileAttributes;

namespace Stratos.Storage.Smb;

/// <summary>The requests that write: folders, a new file, its content, its final name.</summary>
internal sealed partial class SmbConnection
{
    /// <summary>Gets the largest number of bytes one write may send.</summary>
    public int MaxWriteSize => (int)Math.Min(_store.MaxWriteSize, int.MaxValue);

    /// <summary>Creates a folder, or leaves the one that is there.</summary>
    /// <param name="path">The path below the share, with backslashes.</param>
    /// <returns>The status of the server.</returns>
    /// <exception cref="SmbConnectionLostException">Thrown when the connection ended or timed out.</exception>
    public NTStatus CreateFolder(string path)
    {
        try
        {
            var status = Check(_store.CreateFile(
                out var handle, out _, path, AccessMask.GENERIC_READ, FileAttributes.Directory, ShareEverything,
                CreateDisposition.FILE_OPEN_IF, CreateOptions.FILE_DIRECTORY_FILE, null));
            if (status == NTStatus.STATUS_SUCCESS)
            {
                Close(handle);
            }

            return status;
        }
        catch (Exception exception) when (IsLost(exception))
        {
            throw Lost(exception);
        }
    }

    /// <summary>Creates a file that must not exist yet, open for writing, renaming and deleting.</summary>
    /// <param name="path">The path below the share, with backslashes.</param>
    /// <param name="handle">The handle on success.</param>
    /// <returns>The status of the server.</returns>
    /// <exception cref="SmbConnectionLostException">Thrown when the connection ended or timed out.</exception>
    public NTStatus CreateNewFile(string path, out object? handle)
    {
        try
        {
            return Check(_store.CreateFile(
                out handle, out _, path, AccessMask.GENERIC_WRITE | AccessMask.DELETE | AccessMask.SYNCHRONIZE, FileAttributes.Normal, ShareAccess.None,
                CreateDisposition.FILE_CREATE, CreateOptions.FILE_NON_DIRECTORY_FILE | CreateOptions.FILE_SYNCHRONOUS_IO_ALERT, null));
        }
        catch (Exception exception) when (IsLost(exception))
        {
            throw Lost(exception);
        }
    }

    /// <summary>Writes a range of an open file.</summary>
    /// <param name="handle">The handle of the file.</param>
    /// <param name="offset">Where the range starts.</param>
    /// <param name="data">The bytes, at most <see cref="MaxWriteSize"/>.</param>
    /// <param name="written">How many bytes the server took.</param>
    /// <returns>The status of the server.</returns>
    /// <exception cref="SmbConnectionLostException">Thrown when the connection ended or timed out.</exception>
    public NTStatus Write(object handle, long offset, byte[] data, out int written)
    {
        try
        {
            return Check(_store.WriteFile(out written, handle, offset, data));
        }
        catch (Exception exception) when (IsLost(exception))
        {
            throw Lost(exception);
        }
    }

    /// <summary>Asks the server to put what was written onto its disk.</summary>
    /// <param name="handle">The handle of the file.</param>
    /// <returns>The status of the server.</returns>
    /// <exception cref="SmbConnectionLostException">Thrown when the connection ended or timed out.</exception>
    public NTStatus Flush(object handle)
    {
        try
        {
            return Check(_store.FlushFileBuffers(handle));
        }
        catch (Exception exception) when (IsLost(exception))
        {
            throw Lost(exception);
        }
    }

    /// <summary>Gives an open file another name on the share.</summary>
    /// <param name="handle">The handle of the file.</param>
    /// <param name="path">The new path below the share, with backslashes.</param>
    /// <param name="replace">Whether a file that has this name is replaced.</param>
    /// <returns>The status of the server.</returns>
    /// <exception cref="SmbConnectionLostException">Thrown when the connection ended or timed out.</exception>
    public NTStatus Rename(object handle, string path, bool replace) =>
        SetInformation(handle, new FileRenameInformationType2 { ReplaceIfExists = replace, FileName = path });

    /// <summary>Marks an open file to be deleted when its handle is closed.</summary>
    /// <param name="handle">The handle of the file.</param>
    /// <returns>The status of the server.</returns>
    /// <exception cref="SmbConnectionLostException">Thrown when the connection ended or timed out.</exception>
    public NTStatus DeleteOnClose(object handle) => SetInformation(handle, new FileDispositionInformation { DeletePending = true });

    private NTStatus SetInformation(object handle, FileInformation information)
    {
        try
        {
            return Check(_store.SetFileInformation(handle, information));
        }
        catch (Exception exception) when (IsLost(exception))
        {
            throw Lost(exception);
        }
    }
}
