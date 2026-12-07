// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Reflection;
using System.Text.RegularExpressions;
using Stratos.Core.Results;

namespace Stratos.Core.Tests.Results;

/// <summary>
/// Rules for every error catalog in Stratos.Core (the static <c>*Errors</c> classes). They run over the
/// whole assembly, so a catalog added later is checked without a new test.
/// </summary>
public sealed partial class ErrorCatalogTests
{
    private static readonly Type[] _catalogs =
    [
        .. typeof(Error).Assembly.GetExportedTypes().Where(type =>
            type is { IsAbstract: true, IsSealed: true } && type.Name.EndsWith("Errors", StringComparison.Ordinal)),
    ];

    /// <summary>Verifies that the scan finds the catalogs, so the other tests cannot pass on an empty list.</summary>
    [Fact]
    public void Catalogs_InCoreAssembly_AreFound()
    {
        // Assert
        _catalogs.Select(type => type.Name).Should().Contain(["LibraryErrors", "AuthErrors"]);
    }

    /// <summary>Verifies that every error code is camelCase segments separated by dots, with at least two segments.</summary>
    [Fact]
    public void Codes_AllCatalogErrors_FollowTheCodeFormat()
    {
        // Act
        var badCodes = GetCatalogErrors().Select(entry => entry.Error.Code).Where(code => !CodeFormat().IsMatch(code));

        // Assert
        badCodes.Should().BeEmpty();
    }

    /// <summary>Verifies that no two catalog members share a code.</summary>
    [Fact]
    public void Codes_AllCatalogErrors_AreUnique()
    {
        // Act
        var duplicates = GetCatalogErrors()
            .GroupBy(entry => entry.Error.Code, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key);

        // Assert
        duplicates.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that each catalog uses one area prefix for all its codes, taken from its name
    /// (<c>LibraryErrors</c> → <c>library.</c>, <c>MediaItemErrors</c> → <c>mediaItem.</c>).
    /// </summary>
    [Fact]
    public void Codes_AllCatalogErrors_StartWithTheCatalogArea()
    {
        // Act
        var wrongArea = GetCatalogErrors()
            .Where(entry => !entry.Error.Code.StartsWith(GetArea(entry.Catalog) + ".", StringComparison.Ordinal))
            .Select(entry => $"{entry.Catalog.Name}.{entry.Member}: {entry.Error.Code}");

        // Assert
        wrongArea.Should().BeEmpty();
    }

    private static string GetArea(Type catalog)
    {
        var name = catalog.Name[..^"Errors".Length];
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    /// <summary>Reads every error a catalog exposes: static properties, and static methods called with sample arguments.</summary>
    private static IEnumerable<(Type Catalog, string Member, Error Error)> GetCatalogErrors()
    {
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (var catalog in _catalogs)
        {
            foreach (var property in catalog.GetProperties(Flags).Where(property => property.PropertyType == typeof(Error)))
            {
                yield return (catalog, property.Name, (Error)property.GetValue(null)!);
            }

            foreach (var method in catalog.GetMethods(Flags).Where(method => method.ReturnType == typeof(Error) && !method.IsSpecialName))
            {
                var arguments = method.GetParameters().Select(parameter => CreateSample(parameter.ParameterType)).ToArray();
                yield return (catalog, method.Name, (Error)method.Invoke(null, arguments)!);
            }
        }
    }

    private static object? CreateSample(Type type) => type == typeof(string)
        ? "sample"
        : type.IsAssignableFrom(typeof(string[])) ? new[] { "sample" }
        : type.IsValueType ? Activator.CreateInstance(type) : null;

    [GeneratedRegex(@"^[a-z][A-Za-z0-9]*(\.[a-z][A-Za-z0-9]*)+$")]
    private static partial Regex CodeFormat();
}
