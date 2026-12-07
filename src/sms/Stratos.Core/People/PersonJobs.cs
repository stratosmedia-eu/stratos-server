// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Items;

namespace Stratos.Core.People;

/// <summary>The crew jobs that make a writer, and how a stored credit maps to a <see cref="PersonKind"/> (VID-08.2b).</summary>
public static class PersonJobs
{
    /// <summary>The writing jobs, in the order they are kept (TMDb has more; they are kept as <see cref="PersonKind.Crew"/>).</summary>
    public static IReadOnlyList<string> WritingJobs { get; } = ["Screenplay", "Writer", "Story", "Novel", "Teleplay", "Creator"];

    /// <summary>Tells whether a job is a writing job.</summary>
    /// <param name="job">The job as TMDb names it.</param>
    /// <returns><c>true</c> for a writing job.</returns>
    public static bool IsWriter(string? job) => job is not null && WritingJobs.Contains(job, StringComparer.Ordinal);

    /// <summary>Gets the place of a writing job in <see cref="WritingJobs"/>, or -1.</summary>
    /// <param name="job">The job.</param>
    /// <returns>The place, or -1 when it is not a writing job.</returns>
    public static int WriterRank(string? job)
    {
        for (var index = 0; index < WritingJobs.Count; index++)
        {
            if (string.Equals(WritingJobs[index], job, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Maps a stored credit to the person's part.</summary>
    /// <param name="creditKind">The stored kind: <c>cast</c> or <c>crew</c>.</param>
    /// <param name="job">The stored job of a crew credit.</param>
    /// <returns>Actor for cast; Director or Writer by job; otherwise Crew.</returns>
    public static PersonKind KindOf(string creditKind, string? job) =>
        creditKind == "cast" ? PersonKind.Actor
        : string.Equals(job, "Director", StringComparison.Ordinal) ? PersonKind.Director
        : IsWriter(job) ? PersonKind.Writer
        : PersonKind.Crew;

    /// <summary>Gets the job stored for a person: the person's own job, or the job named by a director or writer kind.</summary>
    /// <param name="person">The person.</param>
    /// <returns>The job, or <c>null</c> for a crew person with none.</returns>
    public static string? JobOf(ItemPerson person) =>
        person.Job ?? person.Kind switch
        {
            PersonKind.Director => "Director",
            PersonKind.Writer => "Writer",
            _ => null,
        };
}
