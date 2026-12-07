// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests.Storage;

/// <summary>Tests for <see cref="StorageCredentials"/>: a secret that must not show up in text by accident.</summary>
public sealed class StorageCredentialsTests
{
    /// <summary>Verifies that neither the credentials nor a root that carries them print the user name or the password.</summary>
    [Fact]
    public void ToString_CredentialsAndRootWithCredentials_ShowNoSecret()
    {
        // Arrange
        var credentials = new StorageCredentials("media-reader", "correct horse battery", "WORKGROUP");
        var root = new StorageRoot(StorageKind.Smb, "smb://nas/media", credentials);

        // Act
        var texts = new[] { credentials.ToString(), root.ToString(), $"{credentials}", string.Format(null, "{0}", root) };

        // Assert
        texts.Should().AllSatisfy(text => text.Should().NotContainAny("media-reader", "correct horse battery", "WORKGROUP"));
        root.ToString().Should().Contain("smb://nas/media");
    }

    /// <summary>Verifies that credentials compare by value, so two roots with the same logon share their connections.</summary>
    [Fact]
    public void Equals_SameValues_AreEqual()
    {
        // Arrange
        var first = new StorageCredentials("reader", "secret");
        var second = new StorageCredentials("reader", "secret", " ");

        // Act
        var equal = first == second;

        // Assert
        equal.Should().BeTrue();
        second.Domain.Should().BeNull();
        (first == new StorageCredentials("reader", "other")).Should().BeFalse();
    }

    /// <summary>Verifies that a password is kept exactly as given, with its spaces, and may be empty.</summary>
    [Fact]
    public void Constructor_PasswordWithSpaces_IsNotTrimmed()
    {
        // Act
        var credentials = new StorageCredentials("reader", "  pass word  ");
        var empty = new StorageCredentials("reader", string.Empty);

        // Assert
        credentials.Password.Should().Be("  pass word  ");
        empty.Password.Should().BeEmpty();
    }

    /// <summary>Verifies that credentials without a user name, or with an oversized value, cannot be created.</summary>
    /// <param name="userName">The user name.</param>
    /// <param name="passwordLength">The length of the password.</param>
    [Theory]
    [InlineData("", 5)]
    [InlineData("   ", 5)]
    [InlineData("reader", StorageCredentials.MaxLength + 1)]
    public void Constructor_NoUserNameOrTooLong_Throws(string userName, int passwordLength)
    {
        // Act
        var act = () => new StorageCredentials(userName, new string('x', passwordLength));

        // Assert
        act.Should().Throw<ArgumentException>();
    }
}
