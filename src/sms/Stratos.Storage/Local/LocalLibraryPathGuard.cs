// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Sdk.Libraries;

namespace Stratos.Storage.Local;

/// <summary>The <see cref="ILibraryPathGuard"/> for this server's own file system.</summary>
/// <param name="libraries">Gives the roots of every library.</param>
/// <remarks>
/// The roots are read on every call: one small query, against a file read that follows it. A root that is offline or
/// missing simply contains nothing.
/// </remarks>
public sealed class LocalLibraryPathGuard(ILibraryRepository libraries) : ILibraryPathGuard
{
    /// <inheritdoc/>
    public async Task<bool> IsInsideLibraryAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);

        if (!HasSafeForm(path) || FinalPath.Resolve(path) is not { } target)
        {
            return false;
        }

        var all = await libraries.ListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var root in all.SelectMany(library => library.Roots).Where(root => root.Kind == StorageKind.Local))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Path.IsPathFullyQualified(root.Location)
                && FinalPath.Resolve(root.Location) is { } rootTarget
                && RootLocation.Contains(StorageKind.Local, rootTarget, target))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Refuses what must never reach the file system, before anything is resolved.</summary>
    private static bool HasSafeForm(string path)
    {
        if (path.Length == 0 || path.Length > LibraryRoot.MaxLocationLength || path.Any(char.IsControl) || !Path.IsPathFullyQualified(path))
        {
            return false;
        }

        // Windows device paths (\\?\, \\.\) skip the normal path rules.
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return false;
        }

        char[] separators = OperatingSystem.IsWindows() ? ['\\', '/'] : ['/'];
        return path.Split(separators).All(segment => !IsDotSegment(segment) && !IsDotSegment(Uri.UnescapeDataString(segment)));
    }

    private static bool IsDotSegment(string segment) => segment is "." or "..";
}
