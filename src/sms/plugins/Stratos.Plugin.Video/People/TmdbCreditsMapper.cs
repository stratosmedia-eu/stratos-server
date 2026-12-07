// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.People;
using Stratos.Plugin.Video.Metadata.Tmdb;
using Stratos.Sdk.Items;

namespace Stratos.Plugin.Video.People;

/// <summary>Turns TMDb credits into the people an item keeps (VID-07): the main cast, the directors, and the main writers.</summary>
internal static class TmdbCreditsMapper
{
    /// <summary>Maps credits: every cast member, then every crew member (VID-08.2b). Nobody is kept twice in the same part.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="credits">The credits.</param>
    /// <param name="imageBaseUrl">TMDb's image base address, an https address ending in a slash.</param>
    /// <returns>Actors in billing order, then directors, then writers, then the other crew; numbered from 0.</returns>
    public static IReadOnlyList<ItemPerson> Map(Guid itemId, TmdbCredits credits, string imageBaseUrl)
    {
        ArgumentNullException.ThrowIfNull(credits);
        var people = new List<ItemPerson>();

        void Add(PersonKind kind, long id, string? name, string? role, string? job, string? department, string? profile)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            people.Add(new ItemPerson(
                itemId, people.Count, kind, name.Trim(), string.IsNullOrWhiteSpace(role) ? null : role.Trim(), id > 0 ? id : null,
                string.IsNullOrEmpty(profile) || imageBaseUrl.Length == 0 ? null : $"{imageBaseUrl}w185{profile}",
                string.IsNullOrWhiteSpace(job) ? null : job.Trim(), string.IsNullOrWhiteSpace(department) ? null : department.Trim()));
        }

        foreach (var actor in (credits.Cast ?? []).OrderBy(each => each.Order).DistinctBy(each => each.Id))
        {
            Add(PersonKind.Actor, actor.Id, actor.Name, actor.Character, null, null, actor.ProfilePath);
        }

        var crew = (credits.Crew ?? []).DistinctBy(each => (each.Id, each.Job)).ToList();
        foreach (var director in crew.Where(each => each.Job == "Director"))
        {
            Add(PersonKind.Director, director.Id, director.Name, null, director.Job, director.Department, director.ProfilePath);
        }

        foreach (var writer in crew.Where(each => PersonJobs.IsWriter(each.Job)).OrderBy(each => PersonJobs.WriterRank(each.Job)))
        {
            Add(PersonKind.Writer, writer.Id, writer.Name, writer.Job, writer.Job, writer.Department, writer.ProfilePath);
        }

        foreach (var other in crew.Where(each => each.Job != "Director" && !PersonJobs.IsWriter(each.Job)))
        {
            Add(PersonKind.Crew, other.Id, other.Name, null, other.Job, other.Department, other.ProfilePath);
        }

        return people;
    }
}
