// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Audiobooks.Model;

/// <summary>What a person did on an audiobook. Stored in lower case (<c>author</c>, <c>narrator</c>).</summary>
public enum BookPersonRole
{
    /// <summary>Wrote the book.</summary>
    Author,

    /// <summary>Reads it aloud.</summary>
    Narrator,
}
