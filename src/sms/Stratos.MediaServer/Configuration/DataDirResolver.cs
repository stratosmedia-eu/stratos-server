// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Configuration;

/// <summary>Decides where the server's data directory is.</summary>
internal static class DataDirResolver
{
    /// <summary>The environment variable that names the data directory.</summary>
    public const string EnvironmentVariable = "STRATOS_DATA_DIR";

    /// <summary>The data directory inside a container, the usual volume mount point for media servers.</summary>
    public const string ContainerDataDir = "/config";

    /// <summary>The variable the official .NET container images set to <c>true</c>.</summary>
    private const string ContainerVariable = "DOTNET_RUNNING_IN_CONTAINER";

    private const string FolderName = "Stratos";

    /// <summary>Resolves the data directory on this machine.</summary>
    /// <param name="configured">The value of <c>Stratos:DataDir</c>, or empty.</param>
    /// <returns>The absolute path of the data directory.</returns>
    public static string Resolve(string? configured) => Resolve(
        configured,
        Environment.GetEnvironmentVariable,
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        AppContext.BaseDirectory);

    /// <summary>
    /// Resolves the data directory: the <c>STRATOS_DATA_DIR</c> environment variable, then the configured
    /// value, then <c>/config</c> in a container, then the operating system's application-data folder.
    /// </summary>
    /// <param name="configured">The value of <c>Stratos:DataDir</c>, or empty.</param>
    /// <param name="getEnvironmentVariable">Reads an environment variable.</param>
    /// <param name="localAppData">The per-user application-data folder; empty when the user has none (a service account without a home).</param>
    /// <param name="baseDirectory">The folder of the server binaries, the last resort.</param>
    /// <returns>The absolute path of the data directory.</returns>
    public static string Resolve(
        string? configured,
        Func<string, string?> getEnvironmentVariable,
        string localAppData,
        string baseDirectory)
    {
        if (getEnvironmentVariable(EnvironmentVariable) is { } fromEnvironment && !string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return Path.GetFullPath(fromEnvironment.Trim());
        }

        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(configured.Trim());
        }

        if (string.Equals(getEnvironmentVariable(ContainerVariable), "true", StringComparison.OrdinalIgnoreCase))
        {
            return ContainerDataDir;
        }

        return string.IsNullOrWhiteSpace(localAppData)
            ? Path.GetFullPath(Path.Combine(baseDirectory, "data"))
            : Path.Combine(localAppData, FolderName);
    }
}
