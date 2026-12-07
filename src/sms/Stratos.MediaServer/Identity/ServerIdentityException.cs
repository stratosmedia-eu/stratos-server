// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Identity;

/// <summary>
/// Thrown at start-up when the stored identity of the server cannot be used. The server never replaces a
/// damaged identity on its own: a new key would silently cut off every client that trusts the old one.
/// The message is written for the person who starts the server and never contains key material.
/// </summary>
/// <param name="message">What is wrong and what to do about it.</param>
/// <param name="innerException">The error that caused this one, if any.</param>
internal sealed class ServerIdentityException(string message, Exception? innerException = null) : Exception(message, innerException);
