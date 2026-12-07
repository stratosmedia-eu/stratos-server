// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Database.Postgres.Access;

/// <summary>
/// The visibility filter (DECISIONS.md D-13) in PostgreSQL's SQL: the one place it is written for this provider. Every item
/// query and <see cref="ContentAccessPolicy"/> use it, with the profile in the parameter <c>@ProfileId</c>.
/// </summary>
/// <remarks>
/// The rule: the profile exists, and
/// <list type="bullet">
/// <item><description>for a <b>home-video</b> library (HOMEVID): the profile's account owns it, or the owner shared it with
/// that account. Nothing else counts: not "all libraries" (household accounts), not the server admin's grants, not an
/// invite;</description></item>
/// <item><description>for any other library: the profile's account sees every library, or was given this one.</description></item>
/// </list>
/// </remarks>
internal static class Visibility
{
    /// <summary>The filter for media items under the alias <c>i</c>.</summary>
    public const string Item = Start + "i.library_id" + End;

    /// <summary>The filter for libraries under the alias <c>l</c>.</summary>
    public const string Library = Start + "l.id" + End;

    private const string Start = """
        EXISTS (
            SELECT 1 FROM profiles AS viewer
            JOIN accounts AS viewer_account ON viewer_account.id = viewer.account_id
            JOIN libraries AS seen ON seen.id = 
        """;

    private const string End = """

            WHERE viewer.id = @ProfileId
              AND (CASE WHEN seen.content = 'homeVideos'
                        THEN seen.owner_account_id = viewer_account.id
                             OR EXISTS (SELECT 1 FROM library_shares AS shared
                                        WHERE shared.library_id = seen.id AND shared.account_id = viewer_account.id)
                        ELSE viewer_account.all_libraries
                             OR EXISTS (SELECT 1 FROM account_libraries AS granted
                                        WHERE granted.account_id = viewer_account.id AND granted.library_id = seen.id)
                   END))
        """;
}
