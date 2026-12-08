// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Items;

/// <summary>
/// A person who worked on an item (VID-07): an actor with the character, a director, or a writer. Part of
/// <see cref="MediaItemDetailDto.People"/>.
/// </summary>
/// <param name="Name">The person's name.</param>
/// <param name="Kind">The part the person has.</param>
/// <param name="Order">The place in the credits among the people of the same kind, from 0 (the billing order for actors).</param>
/// <param name="Role">For an actor: the character. For a writer: the credit, such as <c>Screenplay</c>. Omitted when unknown.</param>
/// <param name="Job">The crew job as TMDb names it, such as <c>Editor</c>. Omitted for actors and when unknown.</param>
/// <param name="Department">The crew department, such as <c>Editing</c>. Omitted when unknown.</param>
/// <param name="ImageUrl">
/// The path of the person's picture, such as <c>/api/v1/items/{id}/people/3/image</c>; the server fetches and caches it.
/// Omitted when the person has no picture. Accepts the image query of the item images (<c>maxWidth</c>, <c>maxHeight</c>, <c>quality</c>).
/// </param>
public sealed record PersonDto(string Name, PersonKind Kind, int Order, string? Role = null, string? ImageUrl = null, string? Job = null, string? Department = null)
{
    /// <summary>Gets the server's person identifier for the person page and filmography. Omitted when the credit has no person record.</summary>
    public Guid? Id { get; init; }
}
