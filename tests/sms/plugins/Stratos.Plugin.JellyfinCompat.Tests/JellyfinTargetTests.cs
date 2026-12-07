// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;

namespace Stratos.Plugin.JellyfinCompat.Tests;

/// <summary>Keeps <see cref="JellyfinTarget"/> true to the pinned Jellyfin checkout (JFC-07).</summary>
public sealed partial class JellyfinTargetTests
{
    [GeneratedRegex(@"AssemblyVersion\(""([0-9.]+)""\)")]
    private static partial Regex AssemblyVersionPattern();

    /// <summary>Verifies that the version we report is the one in the pinned checkout's <c>SharedVersion.cs</c>.</summary>
    [Fact]
    public void Version_PinnedCheckout_MatchesSharedVersion()
    {
        // Arrange
        var root = FindRepositoryRoot();
        var file = Path.Combine(root, "upstream", "jellyfin", "SharedVersion.cs");
        Assert.SkipUnless(File.Exists(file), "upstream/jellyfin is not fetched here (bash upstream/fetch-upstream.sh).");

        // Act
        var match = AssemblyVersionPattern().Match(File.ReadAllText(file));

        // Assert
        match.Success.Should().BeTrue();
        JellyfinTarget.Version.Should().Be(match.Groups[1].Value);
    }

    /// <summary>Verifies that the route table was generated from the commit the target names.</summary>
    [Fact]
    public void Commit_RouteTable_NamesTheSameCommit()
    {
        var table = File.ReadAllText(Path.Combine(
            FindRepositoryRoot(), "src", "sms", "plugins", "Stratos.Plugin.JellyfinCompat", "Routes", "jellyfin-routes.tsv"));

        table.Should().Contain("@ " + JellyfinTarget.Commit + ".");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Stratos.Sms.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Stratos.Sms.slnx not found above the test output.");
    }
}
