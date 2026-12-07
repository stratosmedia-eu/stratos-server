// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Storage.Smb;

/// <summary>
/// The connection to the SMB server ended, or can no longer be trusted, while a request was in flight.
/// The connection is not used again.
/// </summary>
internal sealed class SmbConnectionLostException : IOException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What happened, without host, user, or password.</param>
    /// <param name="innerException">The error of the SMB client, if there was one.</param>
    public SmbConnectionLostException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
