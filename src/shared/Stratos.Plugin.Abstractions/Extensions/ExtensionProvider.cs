// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Abstractions.Extensions;

/// <summary>
/// The plain <see cref="IExtensionProvider{TExtension}"/>: every registered extension, in priority order.
/// </summary>
/// <remarks>
/// A host registers it once for all extension points, as an open generic:
/// <c>services.AddScoped(typeof(IExtensionProvider&lt;&gt;), typeof(ExtensionProvider&lt;&gt;))</c>.
/// A host that needs more (leaving out quarantined extensions, for example) supplies its own provider.
/// </remarks>
/// <typeparam name="TExtension">The extension point.</typeparam>
/// <param name="extensions">The registered extensions, in registration order.</param>
public sealed class ExtensionProvider<TExtension>(IEnumerable<TExtension> extensions) : IExtensionProvider<TExtension>
    where TExtension : IExtension
{
    /// <inheritdoc/>
    public IReadOnlyList<TExtension> Extensions { get; } =
        [.. (extensions ?? throw new ArgumentNullException(nameof(extensions))).OrderBy(extension => extension.Priority)];
}
