// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Reflection;
using System.Text.Json.Serialization;
using Stratos.Sdk.Errors;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Tests;

/// <summary>
/// Rules every type in the SDK must follow (api-conventions.md, DECISIONS.md D-09). They run over
/// the whole assembly, so a type added later is checked without a new test.
/// </summary>
public sealed class ContractRulesTests
{
    private static readonly Type[] _exportedTypes = typeof(MediaType).Assembly.GetExportedTypes();

    /// <summary>The contract types that cross the wire: every public record outside the helper namespaces.</summary>
    private static readonly Type[] _wireTypes =
    [
        .. _exportedTypes.Where(type =>
            type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }
            && type.GetMethod("<Clone>$") is not null),
    ];

    /// <summary>
    /// Verifies that every enum carries the camelCase string converter, so it never reaches the wire as a number.
    /// </summary>
    [Fact]
    public void Enums_All_CarryTheCamelCaseConverter()
    {
        // Act
        var missing = _exportedTypes
            .Where(type => type.IsEnum)
            .Where(type => type.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType
                != typeof(CamelCaseEnumConverter<>).MakeGenericType(type))
            .Select(type => type.Name);

        // Assert
        missing.Should().BeEmpty("every SDK enum is declared with [JsonConverter(typeof(CamelCaseEnumConverter<T>))]");
    }

    /// <summary>
    /// Verifies that every contract record is registered on the source-generated context, so AOT clients can serialize it.
    /// </summary>
    [Fact]
    public void WireTypes_All_AreRegisteredOnStratosJsonContext()
    {
        // Act
        var missing = _wireTypes
            .Where(type => StratosJsonContext.Default.GetTypeInfo(type) is null)
            .Select(type => type.Name);

        // Assert
        _wireTypes.Should().HaveCountGreaterThan(20);
        missing.Should().BeEmpty("every contract type needs a [JsonSerializable] line on StratosJsonContext");
    }

    /// <summary>
    /// Verifies that identifiers are <see cref="Guid"/> values. The exceptions are the W3C trace ID of a problem
    /// and the identifiers of a plugin, an app and an Orbit package, names their authors choose (<c>video</c>,
    /// <c>trivia</c>) and, for a plugin, the key of its configuration; and the key ID of a catalog signature, a fingerprint.
    /// </summary>
    [Fact]
    public void Properties_NamedAsIdentifiers_AreGuids()
    {
        // Act
        var violations = GetWireProperties()
            .Where(property => property.Name == "Id" || property.Name.EndsWith("Id", StringComparison.Ordinal))
            .Where(property => !(property.DeclaringType == typeof(ProblemDetailsDto) && property.Name == nameof(ProblemDetailsDto.TraceId)))
            .Where(property => !(property.DeclaringType == typeof(Stratos.Sdk.Plugins.PluginDto) && property.Name == nameof(Stratos.Sdk.Plugins.PluginDto.Id)))
            .Where(property => !(property.DeclaringType == typeof(Stratos.Sdk.Apps.AppDto) && property.Name == nameof(Stratos.Sdk.Apps.AppDto.Id)))
            .Where(property => !(property.DeclaringType == typeof(Stratos.Sdk.Store.PackageManifestDto) && property.Name == nameof(Stratos.Sdk.Store.PackageManifestDto.Id)))
            .Where(property => !(property.DeclaringType == typeof(Stratos.Sdk.Store.CatalogEntryDto) && property.Name == nameof(Stratos.Sdk.Store.CatalogEntryDto.Id)))
            .Where(property => !(property.DeclaringType == typeof(Stratos.Sdk.Store.PackageListingDto) && property.Name == nameof(Stratos.Sdk.Store.PackageListingDto.Id)))
            .Where(property => !(property.DeclaringType == typeof(Stratos.Sdk.Store.CatalogSignatureDto) && property.Name == nameof(Stratos.Sdk.Store.CatalogSignatureDto.KeyId)))
            .Where(property => (Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) != typeof(Guid))
            .Select(Describe);

        // Assert
        violations.Should().BeEmpty("IDs are UUIDv7 values, never integers or strings");
    }

    /// <summary>
    /// Verifies that durations and positions are <see cref="long"/> milliseconds with an <c>Ms</c>
    /// suffix, and that no contract uses <see cref="TimeSpan"/>.
    /// </summary>
    [Fact]
    public void Properties_DurationsAndPositions_AreLongMilliseconds()
    {
        // Arrange
        var properties = GetWireProperties().ToArray();

        // Act
        var wronglyTyped = properties
            .Where(property => property.Name.Contains("Duration", StringComparison.Ordinal)
                || property.Name.Contains("Position", StringComparison.Ordinal)
                || property.Name.EndsWith("Ms", StringComparison.Ordinal))
            .Where(property => !property.Name.EndsWith("Ms", StringComparison.Ordinal)
                || (Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) != typeof(long))
            .Select(Describe);
        var timeSpans = properties
            .Where(property => (Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) == typeof(TimeSpan))
            .Select(Describe);

        // Assert
        wronglyTyped.Should().BeEmpty("durations and positions are `long …Ms`");
        timeSpans.Should().BeEmpty("durations cross the wire as milliseconds, not as TimeSpan strings");
    }

    /// <summary>
    /// Verifies that dates are <see cref="DateTimeOffset"/> (or <see cref="DateOnly"/>), never <see cref="DateTime"/>.
    /// </summary>
    [Fact]
    public void Properties_Dates_AreNeverDateTime()
    {
        // Act
        var violations = GetWireProperties()
            .Where(property => (Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) == typeof(DateTime))
            .Select(Describe);

        // Assert
        violations.Should().BeEmpty("a DateTime has no fixed meaning without its Kind; contracts use DateTimeOffset");
    }

    /// <summary>
    /// Verifies the rule that keeps omitted nulls readable: a constructor parameter that may be
    /// <c>null</c> has the default <c>null</c>. Without it, strict reading would demand a member that
    /// writing leaves out.
    /// </summary>
    [Fact]
    public void ConstructorParameters_Nullable_HaveANullDefault()
    {
        // Arrange
        var nullability = new NullabilityInfoContext();

        // Act
        var violations = _wireTypes
            .SelectMany(type => type.GetConstructors())
            .Where(constructor => constructor.GetParameters() is not [{ } only] || only.ParameterType != constructor.DeclaringType)
            .SelectMany(constructor => constructor.GetParameters())
            .Where(parameter => nullability.Create(parameter).ReadState == NullabilityState.Nullable && !parameter.HasDefaultValue)
            .Select(parameter => $"{parameter.Member.DeclaringType!.Name}({parameter.Name})");

        // Assert
        violations.Should().BeEmpty("an optional record parameter is written as `Type? Name = null`");
    }

    /// <summary>
    /// Verifies that contract records are immutable: no public setters. The extension data of a
    /// problem is the one exception System.Text.Json forces.
    /// </summary>
    [Fact]
    public void Properties_OnWireTypes_HaveNoPublicSetters()
    {
        // Act
        var violations = GetWireProperties()
            .Where(property => property.SetMethod is { IsPublic: true } setter
                && !setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(System.Runtime.CompilerServices.IsExternalInit)))
            .Where(property => !(property.DeclaringType == typeof(ProblemDetailsDto) && property.Name == nameof(ProblemDetailsDto.Extensions)))
            .Select(Describe);

        // Assert
        violations.Should().BeEmpty("contract records use init-only members");
    }

    private static IEnumerable<PropertyInfo> GetWireProperties()
        => _wireTypes.SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly));

    private static string Describe(PropertyInfo property)
        => $"{property.DeclaringType!.Name}.{property.Name} ({property.PropertyType.Name})";
}
