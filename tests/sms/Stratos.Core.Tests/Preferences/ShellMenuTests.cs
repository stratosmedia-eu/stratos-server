// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Preferences;

namespace Stratos.Core.Tests.Preferences;

/// <summary>Tests for <see cref="ShellMenu"/> validation: an entry from the client is never repeated back at full length (L1 of the 2026-10-31 audit).</summary>
public sealed class ShellMenuTests
{
    /// <summary>Verifies that an unknown entry of thousands of characters is cut to the cap in the message, and the start stays readable.</summary>
    [Fact]
    public void Validate_UnknownEntryTooLong_EchoesAtMostTheCap()
    {
        // Arrange
        var entry = new string('x', 5000);
        var menu = new ShellMenu([entry], ["home", "settings"]);

        // Act
        var result = menu.Validate();

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("shellMenu.unknownEntry");
        result.Error.Message.Should().Contain(new string('x', ShellMenuErrors.MaxEchoedLength));
        result.Error.Message.Should().NotContain(new string('x', ShellMenuErrors.MaxEchoedLength + 1));
        result.Error.Message.Length.Should().BeLessThan(ShellMenuErrors.MaxEchoedLength + 64);
    }

    /// <summary>Verifies that a library entry the library check refuses is echoed whole, because a real entry is shorter than the cap.</summary>
    [Fact]
    public void LibraryNotAvailable_RealEntry_IsEchoedWhole()
    {
        // Arrange
        var entry = $"library:{Guid.CreateVersion7()}";

        // Act
        var error = ShellMenuErrors.LibraryNotAvailable(entry);

        // Assert
        error.Message.Should().Contain(entry);
    }

    /// <summary>Verifies that the long-entry cap also holds for a library entry and for a duplicate.</summary>
    [Fact]
    public void LibraryNotAvailableAndDuplicate_LongEntry_AreCut()
    {
        // Arrange
        var entry = "library:" + new string('y', 3000);

        // Act
        var notAvailable = ShellMenuErrors.LibraryNotAvailable(entry);
        var duplicate = ShellMenuErrors.Duplicate(entry);

        // Assert
        notAvailable.Message.Length.Should().BeLessThan(ShellMenuErrors.MaxEchoedLength + 64);
        duplicate.Message.Length.Should().BeLessThan(ShellMenuErrors.MaxEchoedLength + 96);
    }
}
