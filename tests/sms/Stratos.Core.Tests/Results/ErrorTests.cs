// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk.Errors;

namespace Stratos.Core.Tests.Results;

/// <summary>Tests for <see cref="Error"/> and <see cref="ErrorKind"/>.</summary>
public sealed class ErrorTests
{
    /// <summary>Verifies that the constructor keeps code, message, and kind.</summary>
    [Fact]
    public void Constructor_ValidArguments_SetsProperties()
    {
        // Act
        var error = new Error("library.notFound", "No such library.", ErrorKind.NotFound);

        // Assert
        error.Code.Should().Be("library.notFound");
        error.Message.Should().Be("No such library.");
        error.Kind.Should().Be(ErrorKind.NotFound);
    }

    /// <summary>Verifies that an error cannot be created without a code.</summary>
    /// <param name="code">A missing, empty, or white-space code.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Constructor_BlankCode_Throws(string? code)
    {
        // Act
        var act = () => new Error(code!, "Message.", ErrorKind.Validation);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName(nameof(code));
    }

    /// <summary>Verifies that an error cannot be created without a message.</summary>
    /// <param name="message">A missing, empty, or white-space message.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Constructor_BlankMessage_Throws(string? message)
    {
        // Act
        var act = () => new Error("area.code", message!, ErrorKind.Validation);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName(nameof(message));
    }

    /// <summary>Verifies that a kind outside the enum is rejected.</summary>
    [Fact]
    public void Constructor_UndefinedKind_Throws()
    {
        // Act
        var act = () => new Error("area.code", "Message.", (ErrorKind)99);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("kind");
    }

    /// <summary>Verifies that each factory method sets the kind it is named after.</summary>
    [Fact]
    public void Factories_EachKind_SetMatchingKind()
    {
        // Act
        Error[] errors =
        [
            Error.Validation("a.b", "m"),
            Error.NotFound("a.b", "m"),
            Error.Conflict("a.b", "m"),
            Error.Forbidden("a.b", "m"),
            Error.Unauthorized("a.b", "m"),
            Error.RateLimited("a.b", "m"),
            Error.Unexpected("a.b", "m"),
            Error.Unprocessable("a.b", "m"),
        ];

        // Assert
        errors.Select(error => error.Kind).Should().Equal(Enum.GetValues<ErrorKind>());
    }

    /// <summary>Verifies that two errors with the same code, message, and kind are equal.</summary>
    [Fact]
    public void Equals_SameContent_IsEqual()
    {
        // Arrange
        var first = Error.Conflict("library.nameTaken", "Taken.");
        var second = Error.Conflict("library.nameTaken", "Taken.");

        // Assert
        first.Should().Be(second);
        first.GetHashCode().Should().Be(second.GetHashCode());
        first.Should().NotBe(Error.Conflict("library.nameTaken", "Other."));
    }

    /// <summary>Verifies that the text form shows the code and the message.</summary>
    [Fact]
    public void ToString_Always_ReturnsCodeAndMessage()
    {
        // Act
        var text = Error.NotFound("library.notFound", "No such library.").ToString();

        // Assert
        text.Should().Be("library.notFound: No such library.");
    }

    /// <summary>Verifies that every kind maps to its problem type URI in the SDK catalog.</summary>
    /// <param name="kind">The error kind.</param>
    /// <param name="expected">The problem type URI the API reports for it.</param>
    [Theory]
    [InlineData(ErrorKind.Validation, ProblemTypes.Validation)]
    [InlineData(ErrorKind.NotFound, ProblemTypes.NotFound)]
    [InlineData(ErrorKind.Conflict, ProblemTypes.Conflict)]
    [InlineData(ErrorKind.Forbidden, ProblemTypes.Forbidden)]
    [InlineData(ErrorKind.Unauthorized, ProblemTypes.Unauthorized)]
    [InlineData(ErrorKind.Unprocessable, ProblemTypes.Unprocessable)]
    [InlineData(ErrorKind.Unexpected, ProblemTypes.Internal)]
    public void ToProblemType_DefinedKind_ReturnsCatalogUri(ErrorKind kind, string expected)
    {
        // Act
        var problemType = kind.ToProblemType();

        // Assert
        problemType.Should().Be(expected);
    }

    /// <summary>Verifies that a kind outside the enum has no problem type.</summary>
    [Fact]
    public void ToProblemType_UndefinedKind_Throws()
    {
        // Act
        var act = () => ((ErrorKind)99).ToProblemType();

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
