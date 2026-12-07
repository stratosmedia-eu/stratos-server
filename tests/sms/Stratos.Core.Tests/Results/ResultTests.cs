// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Tests.Results;

/// <summary>Tests for the value-less <see cref="Result"/>.</summary>
public sealed class ResultTests
{
    private static readonly Error _error = Error.NotFound("thing.notFound", "No such thing.");

    /// <summary>Verifies that a success reports success and has no error to read.</summary>
    [Fact]
    public void Success_Always_IsSuccessWithoutError()
    {
        // Act
        var result = Result.Success();
        var readError = () => result.Error;

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.IsFailure.Should().BeFalse();
        readError.Should().Throw<InvalidOperationException>();
    }

    /// <summary>Verifies that the default value of the struct is a success.</summary>
    [Fact]
    public void Default_Always_IsSuccess()
    {
        // Act
        var result = default(Result);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Should().Be(Result.Success());
    }

    /// <summary>Verifies that a failure reports failure and exposes its error.</summary>
    [Fact]
    public void Failure_WithError_IsFailureWithThatError()
    {
        // Act
        var result = Result.Failure(_error);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.IsFailure.Should().BeTrue();
        result.Error.Should().BeSameAs(_error);
    }

    /// <summary>Verifies that a failure needs an error.</summary>
    [Fact]
    public void Failure_NullError_Throws()
    {
        // Act
        var act = () => Result.Failure(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    /// <summary>Verifies that an error converts implicitly to a failed result.</summary>
    [Fact]
    public void ImplicitConversion_FromError_IsFailure()
    {
        // Act
        Result result = _error;

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().BeSameAs(_error);
    }

    /// <summary>Verifies that Match runs only the success function for a success.</summary>
    [Fact]
    public void Match_Success_RunsOnSuccess()
    {
        // Act
        var text = Result.Success().Match(() => "ok", error => error.Code);

        // Assert
        text.Should().Be("ok");
    }

    /// <summary>Verifies that Match runs only the failure function for a failure.</summary>
    [Fact]
    public void Match_Failure_RunsOnFailure()
    {
        // Act
        var text = Result.Failure(_error).Match(() => "ok", error => error.Code);

        // Assert
        text.Should().Be("thing.notFound");
    }

    /// <summary>Verifies that Match rejects missing functions.</summary>
    [Fact]
    public void Match_NullFunction_Throws()
    {
        // Arrange
        var result = Result.Success();

        // Act
        var noSuccess = () => result.Match(null!, error => error.Code);
        var noFailure = () => result.Match(() => "ok", null!);

        // Assert
        noSuccess.Should().Throw<ArgumentNullException>().WithParameterName("onSuccess");
        noFailure.Should().Throw<ArgumentNullException>().WithParameterName("onFailure");
    }

    /// <summary>Verifies that results compare by outcome and error.</summary>
    [Fact]
    public void Equals_SameOutcome_IsEqual()
    {
        // Assert
        Result.Failure(_error).Should().Be(Result.Failure(_error));
        Result.Failure(_error).Should().NotBe(Result.Success());
    }

    /// <summary>Verifies the text form of both outcomes.</summary>
    [Fact]
    public void ToString_BothOutcomes_DescribesOutcome()
    {
        // Assert
        Result.Success().ToString().Should().Be("Success");
        Result.Failure(_error).ToString().Should().Be("Failure(thing.notFound: No such thing.)");
    }
}
