// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Extensions;

namespace Stratos.Plugin.Abstractions.Tests.Extensions;

/// <summary>Tests the ordering rule of extension points.</summary>
public sealed class ExtensionProviderTests
{
    /// <summary>Verifies that extensions are ordered by priority, and by registration order within one priority.</summary>
    [Fact]
    public void Extensions_MixedPriorities_AreOrderedByPriorityThenRegistration()
    {
        // Arrange
        ISample[] registered =
        [
            new Sample("default-1"),
            new PrioritySample("late", 500),
            new PrioritySample("early", 1),
            new Sample("default-2"),
            new PrioritySample("also-100", IExtension.DefaultPriority),
            new PrioritySample("negative", -5),
        ];

        // Act
        var provider = new ExtensionProvider<ISample>(registered);

        // Assert
        provider.Extensions.Select(extension => extension.Name)
            .Should().Equal("negative", "early", "default-1", "default-2", "also-100", "late");
    }

    /// <summary>Verifies that an extension that does not choose a priority gets the default.</summary>
    [Fact]
    public void Priority_NotImplemented_IsTheDefault()
    {
        // Arrange
        ISample extension = new Sample("plain");

        // Assert
        extension.Priority.Should().Be(IExtension.DefaultPriority).And.Be(100);
    }

    /// <summary>Verifies that an extension point nobody adds to yields an empty list.</summary>
    [Fact]
    public void Extensions_NoneRegistered_IsEmpty()
    {
        // Act
        var provider = new ExtensionProvider<ISample>([]);

        // Assert
        provider.Extensions.Should().BeEmpty();
    }

    /// <summary>Verifies that the list is fixed when the provider is created.</summary>
    [Fact]
    public void Extensions_SourceChangesLater_KeepsTheSnapshot()
    {
        // Arrange
        var source = new List<ISample> { new Sample("first") };
        var provider = new ExtensionProvider<ISample>(source);

        // Act
        source.Add(new Sample("second"));

        // Assert
        provider.Extensions.Should().ContainSingle();
    }

    /// <summary>Verifies that a missing extension list is a programming error.</summary>
    [Fact]
    public void Constructor_Null_Throws()
    {
        // Act
        var act = () => new ExtensionProvider<ISample>(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    private interface ISample : IExtension
    {
        string Name { get; }
    }

    private sealed record Sample(string Name) : ISample;

    private sealed record PrioritySample(string Name, int Priority) : ISample;
}
