// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Tests.Results;

/// <summary>Tests for <see cref="Result{T}"/>.</summary>
public sealed class ResultOfTTests
{
    private static readonly Error _error = Error.NotFound("thing.notFound", "No such thing.");

    /// <summary>Verifies that a success exposes its value and has no error to read.</summary>
    [Fact]
    public void Success_WithValue_IsSuccessWithThatValue()
    {
        // Act
        var result = Result.Success(42);
        var readError = () => result.Error;

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.IsFailure.Should().BeFalse();
        result.Value.Should().Be(42);
        readError.Should().Throw<InvalidOperationException>();
    }

    /// <summary>Verifies that a success never carries null.</summary>
    [Fact]
    public void Success_NullValue_Throws()
    {
        // Act
        var act = () => Result.Success<string>(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    /// <summary>Verifies that a failure exposes its error and that reading its value names the error.</summary>
    [Fact]
    public void Failure_WithError_IsFailureWithThatError()
    {
        // Act
        var result = Result.Failure<int>(_error);
        var readValue = () => result.Value;

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.IsFailure.Should().BeTrue();
        result.Error.Should().BeSameAs(_error);
        readValue.Should().Throw<InvalidOperationException>().WithMessage("*thing.notFound*");
    }

    /// <summary>Verifies that a failure needs an error.</summary>
    [Fact]
    public void Failure_NullError_Throws()
    {
        // Act
        var act = () => Result.Failure<int>(null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    /// <summary>Verifies that an unassigned result is a failure, not a success with a default value.</summary>
    [Fact]
    public void Default_Always_IsFailureWithUninitializedError()
    {
        // Act
        var result = default(Result<int>);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("result.uninitialized");
        result.Error.Kind.Should().Be(ErrorKind.Unexpected);
    }

    /// <summary>Verifies that a value converts implicitly to a success.</summary>
    [Fact]
    public void ImplicitConversion_FromValue_IsSuccess()
    {
        // Act
        Result<string> result = "value";

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("value");
    }

    /// <summary>Verifies that a null value does not convert to a success.</summary>
    [Fact]
    public void ImplicitConversion_FromNullValue_Throws()
    {
        // Act
        var act = () =>
        {
            Result<string> result = (string)null!;
            return result;
        };

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    /// <summary>Verifies that an error converts implicitly to a failure.</summary>
    [Fact]
    public void ImplicitConversion_FromError_IsFailure()
    {
        // Act
        Result<string> result = _error;

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().BeSameAs(_error);
    }

    /// <summary>Verifies that Match runs only the success function for a success.</summary>
    [Fact]
    public void Match_Success_RunsOnSuccess()
    {
        // Act
        var text = Result.Success(2).Match(value => $"value {value}", error => error.Code);

        // Assert
        text.Should().Be("value 2");
    }

    /// <summary>Verifies that Match runs only the failure function for a failure.</summary>
    [Fact]
    public void Match_Failure_RunsOnFailure()
    {
        // Act
        var text = Result.Failure<int>(_error).Match(value => $"value {value}", error => error.Code);

        // Assert
        text.Should().Be("thing.notFound");
    }

    /// <summary>Verifies that Match rejects missing functions.</summary>
    [Fact]
    public void Match_NullFunction_Throws()
    {
        // Arrange
        var result = Result.Success(1);

        // Act
        var noSuccess = () => result.Match(null!, error => error.Code);
        var noFailure = () => result.Match(value => "ok", null!);

        // Assert
        noSuccess.Should().Throw<ArgumentNullException>().WithParameterName("onSuccess");
        noFailure.Should().Throw<ArgumentNullException>().WithParameterName("onFailure");
    }

    /// <summary>Verifies that Map transforms the value of a success.</summary>
    [Fact]
    public void Map_Success_TransformsValue()
    {
        // Act
        var result = Result.Success(21).Map(value => (value * 2).ToString(System.Globalization.CultureInfo.InvariantCulture));

        // Assert
        result.Value.Should().Be("42");
    }

    /// <summary>Verifies that Map keeps the error of a failure and does not run the function.</summary>
    [Fact]
    public void Map_Failure_KeepsErrorWithoutRunningFunction()
    {
        // Arrange
        var ran = false;

        // Act
        var result = Result.Failure<int>(_error).Map(value =>
        {
            ran = true;
            return value + 1;
        });

        // Assert
        result.Error.Should().BeSameAs(_error);
        ran.Should().BeFalse();
    }

    /// <summary>Verifies that Map rejects a missing function and a function that returns null.</summary>
    [Fact]
    public void Map_NullFunctionOrNullOutput_Throws()
    {
        // Arrange
        var result = Result.Success(1);

        // Act
        var noFunction = () => result.Map<string>(null!);
        var nullOutput = () => result.Map<string>(_ => null!);

        // Assert
        noFunction.Should().Throw<ArgumentNullException>().WithParameterName("map");
        nullOutput.Should().Throw<ArgumentNullException>();
    }

    /// <summary>Verifies that results compare by outcome, value, and error.</summary>
    [Fact]
    public void Equals_SameOutcome_IsEqual()
    {
        // Assert
        Result.Success(1).Should().Be(Result.Success(1));
        Result.Success(1).Should().NotBe(Result.Success(2));
        Result.Failure<int>(_error).Should().Be(Result.Failure<int>(_error));
        Result.Failure<int>(_error).Should().NotBe(Result.Success(0));
    }

    /// <summary>Verifies that the text form describes the outcome without printing the value.</summary>
    [Fact]
    public void ToString_BothOutcomes_DescribesOutcomeWithoutValue()
    {
        // Assert
        Result.Success("secret").ToString().Should().Be("Success");
        Result.Failure<string>(_error).ToString().Should().Be("Failure(thing.notFound: No such thing.)");
    }
}
