// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Plugin.Protocol;

/// <summary>One metadata provider a worker offers, checked (<see cref="MetadataMessages.FromMessage(V1.ProviderInfo)"/>).</summary>
/// <param name="Name">The provider's lowercase key.</param>
/// <param name="MediaType">The media type it describes.</param>
/// <param name="SupportedKinds">The item kinds it describes, each once.</param>
/// <param name="Priority">
/// When it is asked, lower first, between <see cref="MinPriority"/> and <see cref="MaxPriority"/>. A worker cannot claim
/// a place before the server's own sources: the admin orders providers, the worker only suggests.
/// </param>
public sealed record ProviderDescription(string Name, MediaType MediaType, IReadOnlyList<ItemKind> SupportedKinds, int Priority)
{
    /// <summary>The lowest priority a worker may suggest.</summary>
    public const int MinPriority = 1;

    /// <summary>The highest priority a worker may suggest.</summary>
    public const int MaxPriority = 1000;
}
