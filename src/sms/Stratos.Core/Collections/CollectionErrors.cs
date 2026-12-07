// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Collections;

/// <summary>The errors of collections (COLL-01). Codes start with <c>collection.</c>.</summary>
public static class CollectionErrors
{
    /// <summary>
    /// Gets the error for a collection that does not exist for the asking profile: missing, another profile's, or a server
    /// collection with none of its titles visible to the profile (DECISIONS.md D-13). The same answer for all of them.
    /// </summary>
    /// <param name="collectionId">The identifier.</param>
    /// <returns>A <see cref="ErrorKind.NotFound"/> error.</returns>
    public static Error NotFound(Guid collectionId) => Error.NotFound(
        "collection.notFound",
        $"No collection exists with ID '{collectionId}'.");

    /// <summary>Gets the error for a "fewest titles" setting outside 1 to 100.</summary>
    public static Error MinTitlesInvalid { get; } = Error.Validation(
        "collection.minTitlesInvalid",
        "The fewest titles of an automatic collection is a number from 1 to 100.");

    /// <summary>Gets the error for a name that is empty, too long, or has control characters.</summary>
    public static Error NameInvalid { get; } = Error.Validation(
        "collection.nameInvalid",
        "The name has 1 to 200 characters and no control characters.");

    /// <summary>Gets the error for a sort name that is empty, too long, or has control characters.</summary>
    public static Error SortNameInvalid { get; } = Error.Validation(
        "collection.sortNameInvalid",
        "The sort name has 1 to 200 characters and no control characters.");

    /// <summary>Gets the error for a description that is empty or too long.</summary>
    public static Error OverviewInvalid { get; } = Error.Validation(
        "collection.overviewInvalid",
        "The description has 1 to 10,000 characters.");

    /// <summary>Gets the error for a collection that would hold more titles than allowed.</summary>
    public static Error TooManyItems { get; } = Error.Validation(
        "collection.tooManyItems",
        "A collection holds at most 5,000 titles.");

    /// <summary>Gets the error for an insert index outside the collection.</summary>
    public static Error IndexInvalid { get; } = Error.Validation(
        "collection.indexInvalid",
        "The index is between 0 and the number of titles in the collection.");

    /// <summary>Gets the error for an order that names a title twice.</summary>
    public static Error OrderInvalid { get; } = Error.Validation(
        "collection.orderInvalid",
        "Name each title of the collection at most once.");

    /// <summary>Gets the error for a title that is not in the collection.</summary>
    /// <param name="itemId">The title.</param>
    /// <returns>A <see cref="ErrorKind.NotFound"/> error.</returns>
    public static Error NotMember(Guid itemId) => Error.NotFound(
        "collection.notMember",
        $"The title '{itemId}' is not in this collection.");

    /// <summary>Gets the error for making or changing a server collection without being a server admin.</summary>
    public static Error ServerAdminOnly { get; } = Error.Forbidden(
        "collection.serverAdminOnly",
        "Only a server admin makes and changes server collections.");
}
