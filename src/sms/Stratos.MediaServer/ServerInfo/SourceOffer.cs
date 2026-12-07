// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Reflection;

namespace Stratos.MediaServer.ServerInfo;

/// <summary>
/// Where the source code of the running build is (HOST-08, AGPL-3.0 section 13): the official repository at the version tag
/// or commit the server was built from, or the address the owner of a modified build set.
/// </summary>
/// <param name="Url">The address, or <c>null</c> when nothing is known.</param>
/// <param name="IsModifiedOfficial">
/// <c>true</c> when the build had local changes that are not in the repository but the address still points at the official
/// repository: the offer would name source that is not the running code.
/// </param>
internal sealed record SourceOffer(string? Url, bool IsModifiedOfficial)
{
    /// <summary>The metadata key the build writes the official repository address under.</summary>
    internal const string RepositoryKey = "StratosSourceRepository";

    /// <summary>The metadata key the build writes <c>true</c> or <c>false</c> under: whether the working tree had local changes.</summary>
    internal const string DirtyKey = "StratosSourceDirty";

    /// <summary>Reads the offer of this build.</summary>
    /// <param name="assembly">The server assembly (version and build metadata).</param>
    /// <param name="overrideUrl">The <c>Stratos:SourceUrl</c> setting; empty for none.</param>
    /// <returns>The offer.</returns>
    public static SourceOffer Read(Assembly assembly, string? overrideUrl)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;
        string? Metadata(string key) => assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(attribute => attribute.Key == key)?.Value;
        return Resolve(informational, Metadata(RepositoryKey), Metadata(DirtyKey), overrideUrl);
    }

    /// <summary>Works out the offer from its parts.</summary>
    /// <param name="informationalVersion">The assembly's informational version: <c>0.1.0</c>, <c>0.1.0-alpha.0.5+commit</c>.</param>
    /// <param name="repository">The official repository address the build was made with, or <c>null</c>.</param>
    /// <param name="dirty"><c>"true"</c> when the working tree had local changes, <c>"false"</c> when not, anything else when unknown.</param>
    /// <param name="overrideUrl">The <c>Stratos:SourceUrl</c> setting; empty for none.</param>
    /// <returns>
    /// The setting when given; otherwise a release (no pre-release part) points at its tag <c>v{version}</c>, any other build at
    /// its commit, and a build that knows neither at the repository itself.
    /// </returns>
    public static SourceOffer Resolve(string informationalVersion, string? repository, string? dirty, string? overrideUrl)
    {
        var repo = string.IsNullOrWhiteSpace(repository) ? null : repository.Trim().TrimEnd('/');
        var modified = string.Equals(dirty, "true", StringComparison.OrdinalIgnoreCase);
        var custom = overrideUrl?.Trim();
        if (!string.IsNullOrEmpty(custom))
        {
            return new SourceOffer(custom, modified && repo is not null && custom.StartsWith(repo, StringComparison.OrdinalIgnoreCase));
        }

        if (repo is null)
        {
            return new SourceOffer(null, false);
        }

        var plus = informationalVersion.IndexOf('+', StringComparison.Ordinal);
        var version = plus < 0 ? informationalVersion : informationalVersion[..plus];
        var commit = plus < 0 ? string.Empty : informationalVersion[(plus + 1)..];
        var target = version.Length > 0 && !version.Contains('-', StringComparison.Ordinal) && !modified
            ? $"{repo}/tree/v{version}"
            : commit.Length > 0 ? $"{repo}/tree/{commit}" : repo;
        return new SourceOffer(target, modified);
    }
}
