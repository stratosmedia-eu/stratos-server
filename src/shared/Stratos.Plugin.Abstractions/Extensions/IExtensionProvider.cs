// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Abstractions.Extensions;

/// <summary>Gives the owner of an extension point the extensions that are active for it.</summary>
/// <typeparam name="TExtension">The extension point.</typeparam>
public interface IExtensionProvider<out TExtension>
    where TExtension : IExtension
{
    /// <summary>
    /// Gets the active extensions, ordered by <see cref="IExtension.Priority"/> (lowest first), then by
    /// registration order. Empty when no plugin adds to this extension point.
    /// </summary>
    IReadOnlyList<TExtension> Extensions { get; }
}
