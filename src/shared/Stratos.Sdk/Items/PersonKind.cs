// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Items;

/// <summary>The part a person has in a film or series. Serialized as a camelCase string (<c>"actor"</c>).</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<PersonKind>))]
public enum PersonKind
{
    /// <summary>Plays a character.</summary>
    Actor,

    /// <summary>Directs.</summary>
    Director,

    /// <summary>Writes: screenplay, story, or the book it is based on.</summary>
    Writer,

    /// <summary>Any other crew job (editor, director of photography, composer…); the job itself is in <see cref="PersonDto.Job"/>.</summary>
    Crew,
}
