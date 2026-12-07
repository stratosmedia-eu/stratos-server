// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Abstractions.Apps;

/// <summary>One thing an app asks to be allowed, in words the server admin reads before installing it.</summary>
/// <remarks>
/// The identifier is what the host checks; the description is what a person reads. A description says what the app
/// will do in plain words ("Reads which films your profile has watched"), not how ("calls GET /progress").
/// </remarks>
public sealed record AppPermissionRequest
{
    /// <summary>The maximum length of a description, in characters.</summary>
    public const int MaxDescriptionLength = 200;

    /// <summary>Initializes a new instance of the <see cref="AppPermissionRequest"/> class.</summary>
    /// <param name="id">The permission's identifier, in the format of a plugin identifier (<see cref="PluginDescriptor"/>).</param>
    /// <param name="description">What the permission allows, in plain words. Surrounding white space is removed.</param>
    /// <exception cref="ArgumentException">Thrown when the identifier or the description is not valid.</exception>
    public AppPermissionRequest(string id, string description)
    {
        ArgumentNullException.ThrowIfNull(description);
        if (!PluginDescriptor.IsValidId(id))
        {
            throw new ArgumentException("A permission identifier has the format of a plugin identifier.", nameof(id));
        }

        var text = description.Trim();
        if (text.Length is 0 or > MaxDescriptionLength)
        {
            throw new ArgumentException($"A permission description has 1 to {MaxDescriptionLength} characters.", nameof(description));
        }

        Id = id;
        Description = text;
    }

    /// <summary>Gets the permission's identifier.</summary>
    public string Id { get; }

    /// <summary>Gets what the permission allows, in plain words.</summary>
    public string Description { get; }
}
