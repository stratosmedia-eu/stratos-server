// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Tests;

/// <summary>Tests the hashcash-style proof of work over the relay's nonce (SMRS-04).</summary>
public sealed class RelayProofOfWorkTests
{
    private const string RelayId = "eu-fra-1.relay.example.org";

    private static byte[] Nonce(byte fill) => Enumerable.Repeat(fill, RelayProtocol.NonceBytes).ToArray();

    /// <summary>
    /// Verifies that a solved answer verifies for the same relay, nonce and difficulty, and has the protocol's length.
    /// </summary>
    /// <param name="bits">The difficulty.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(16)]
    public void Solve_AnyDifficulty_AnswerVerifies(int bits)
    {
        // Arrange
        var nonce = Nonce(7);

        // Act
        var answer = RelayProofOfWork.Solve(RelayId, nonce, bits, TestContext.Current.CancellationToken);

        // Assert
        answer.Should().HaveCount(RelayProtocol.PowNonceBytes);
        RelayProofOfWork.Verify(RelayId, nonce, bits, answer).Should().BeTrue();
    }

    /// <summary>
    /// Verifies that an answer is bound to its relay and nonce: the same answer fails for another relay ID or another nonce
    /// (fixed inputs, so the result is deterministic).
    /// </summary>
    [Fact]
    public void Verify_OtherRelayOrNonce_Fails()
    {
        // Arrange
        var nonce = Nonce(1);
        var answer = RelayProofOfWork.Solve(RelayId, nonce, 16, TestContext.Current.CancellationToken);

        // Act
        var otherRelay = RelayProofOfWork.Verify("other.relay.example.org", nonce, 16, answer);
        var otherNonce = RelayProofOfWork.Verify(RelayId, Nonce(2), 16, answer);

        // Assert
        otherRelay.Should().BeFalse();
        otherNonce.Should().BeFalse();
    }

    /// <summary>
    /// Verifies that an answer of the wrong length is refused, and that a weak answer fails a higher difficulty.
    /// </summary>
    [Fact]
    public void Verify_WrongLengthOrTooWeak_Fails()
    {
        // Arrange
        var nonce = Nonce(3);
        var answer = RelayProofOfWork.Solve(RelayId, nonce, 0, TestContext.Current.CancellationToken);

        // Act
        var shortAnswer = RelayProofOfWork.Verify(RelayId, nonce, 0, answer.AsSpan(1));

        // Assert
        shortAnswer.Should().BeFalse();
        RelayProofOfWork.Verify(RelayId, nonce, RelayProtocol.MaxPowBits, answer).Should().BeFalse("answer 0 does not happen to meet 24 bits for this nonce");
    }

    /// <summary>
    /// Verifies the leading-zero-bit count on crafted hashes, including bits across a byte boundary.
    /// </summary>
    /// <param name="hex">The first bytes of the hash, in hex.</param>
    /// <param name="bits">The difficulty asked.</param>
    /// <param name="expected">Whether the hash meets it.</param>
    [Theory]
    [InlineData("FF00", 0, true)]
    [InlineData("7F00", 1, true)]
    [InlineData("8000", 1, false)]
    [InlineData("0000", 16, true)]
    [InlineData("0001", 16, false)]
    [InlineData("0001", 15, true)]
    [InlineData("001F", 11, true)]
    [InlineData("0020", 11, false)]
    public void HasLeadingZeroBits_CraftedHashes_CountsBits(string hex, int bits, bool expected)
    {
        // Arrange
        var hash = Convert.FromHexString(hex.PadRight(64, 'F'));

        // Act
        var result = RelayProofOfWork.HasLeadingZeroBits(hash, bits);

        // Assert
        result.Should().Be(expected);
    }

    /// <summary>
    /// Verifies that a difficulty outside the protocol's range, a wrong nonce length or an invalid relay ID is a programmer error.
    /// </summary>
    [Fact]
    public void Solve_OutOfRangeInputs_Throws()
    {
        // Act
        var tooHard = () => RelayProofOfWork.Solve(RelayId, Nonce(0), RelayProtocol.MaxPowBits + 1);
        var negative = () => RelayProofOfWork.Verify(RelayId, Nonce(0), -1, new byte[RelayProtocol.PowNonceBytes]);
        var shortNonce = () => RelayProofOfWork.Solve(RelayId, new byte[4], 1);
        var badRelay = () => RelayProofOfWork.Solve("Not A Host", Nonce(0), 1);

        // Assert
        tooHard.Should().Throw<ArgumentException>();
        negative.Should().Throw<ArgumentException>();
        shortNonce.Should().Throw<ArgumentException>();
        badRelay.Should().Throw<ArgumentException>();
    }

    /// <summary>
    /// Verifies that a search can be cancelled: a peer is never stuck in the work.
    /// </summary>
    [Fact]
    public void Solve_Cancelled_Throws()
    {
        // Arrange
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        // Act
        var act = () => RelayProofOfWork.Solve(RelayId, Nonce(0), RelayProtocol.MaxPowBits, cancelled.Token);

        // Assert
        act.Should().Throw<OperationCanceledException>();
    }
}
