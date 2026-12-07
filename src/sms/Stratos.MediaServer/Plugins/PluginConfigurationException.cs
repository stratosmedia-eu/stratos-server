// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Plugins;

/// <summary>
/// Thrown at start-up when the <c>Plugins</c> configuration cannot be applied to the plugins of this server.
/// The message is written for the person who starts the server.
/// </summary>
/// <param name="message">What is wrong and which configuration key to change.</param>
internal sealed class PluginConfigurationException(string message) : Exception(message);
