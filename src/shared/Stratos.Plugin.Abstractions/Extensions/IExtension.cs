// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Abstractions.Extensions;

/// <summary>
/// The base of every extension point: a small interface that a plugin (or the server) defines so that
/// other plugins can add to its work.
/// </summary>
/// <remarks>
/// <para>
/// <b>Defining an extension point.</b> Declare an interface that inherits this one, in the MIT contract
/// package of whoever owns it (<see cref="Video.IVideoMetadataEnricher"/> is the first). Its methods take
/// and return plain data and a <see cref="CancellationToken"/>.
/// </para>
/// <para>
/// <b>Adding to one.</b> A plugin registers its implementation in
/// <see cref="IStratosPlugin.ConfigureServices"/> like any other service:
/// <c>services.AddScoped&lt;IVideoMetadataEnricher, MyEnricher&gt;()</c>.
/// </para>
/// <para>
/// <b>Using one.</b> The owner asks for <see cref="IExtensionProvider{TExtension}"/> and calls the
/// extensions in the order it returns. Extensions belong to other authors: the owner must expect any of
/// them to fail or to be slow, and carry on without it.
/// </para>
/// </remarks>
public interface IExtension
{
    /// <summary>The priority of an extension that does not choose one.</summary>
    const int DefaultPriority = 100;

    /// <summary>
    /// Gets where this extension runs among the others of its extension point: lower numbers run first.
    /// Extensions with the same priority run in the order they were registered.
    /// </summary>
    int Priority => DefaultPriority;
}
