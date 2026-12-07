// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;

namespace Stratos.Relay.Protocol.Tests;

/// <summary>Tests that every message survives a write and a read, and that the readers refuse anything else.</summary>
public sealed class RelayMessageReaderTests
{
    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>
    /// Verifies that a hello written and read back is equal, and is written with the version and type first.
    /// </summary>
    [Fact]
    public void Hello_RoundTrip_IsEqual()
    {
        // Arrange
        var hello = new RelayHello("relay.example.org", RelayEncoding.Encode(new byte[32]));

        // Act
        var bytes = RelayMessageWriter.Write(hello);
        var ok = RelayMessageReader.TryReadHello(bytes, out var read, out _);

        // Assert
        ok.Should().BeTrue();
        read.Should().Be(hello);
        Encoding.UTF8.GetString(bytes).Should().StartWith("""{"v":1,"type":"relay.hello",""");
    }

    /// <summary>
    /// Verifies that a registration written and read back is equal.
    /// </summary>
    [Fact]
    public void Register_RoundTrip_IsEqual()
    {
        // Arrange
        var register = new ServerRegister(Guid.CreateVersion7().ToString("D"), RelayEncoding.Encode(new byte[32]), 1_798_000_000_000, RelayEncoding.Encode(new byte[64]));

        // Act
        var ok = RelayMessageReader.TryReadRegister(RelayMessageWriter.Write(register), out var read, out _);

        // Assert
        ok.Should().BeTrue();
        read.Should().Be(register);
    }

    /// <summary>
    /// Verifies that a welcome written and read back carries the same capabilities.
    /// </summary>
    [Fact]
    public void Welcome_RoundTrip_KeepsCapabilities()
    {
        // Arrange
        var welcome = new RelayWelcome([RelayCapabilities.ConnectionHelp]);

        // Act
        var ok = RelayMessageReader.TryReadWelcome(RelayMessageWriter.Write(welcome), out var read, out _);

        // Assert
        ok.Should().BeTrue();
        read!.Capabilities.Should().Equal(RelayCapabilities.ConnectionHelp);
    }

    /// <summary>
    /// Verifies that a client-key change written and read back keeps both lists, and that an omitted list is null.
    /// </summary>
    [Fact]
    public void Clients_RoundTrip_KeepsLists()
    {
        // Arrange
        var key = RelayEncoding.Encode(new byte[32]);
        var both = new ServerClients([key], [key]);
        var addOnly = new ServerClients([key], null);

        // Act
        RelayMessageReader.TryReadClients(RelayMessageWriter.Write(both), out var readBoth, out _).Should().BeTrue();
        var addOnlyBytes = RelayMessageWriter.Write(addOnly);
        RelayMessageReader.TryReadClients(addOnlyBytes, out var readAddOnly, out _).Should().BeTrue();

        // Assert
        readBoth!.Add.Should().Equal(key);
        readBoth.Remove.Should().Equal(key);
        readAddOnly!.Remove.Should().BeNull();
        Encoding.UTF8.GetString(addOnlyBytes).Should().NotContain("remove");
    }

    /// <summary>
    /// Verifies that an error message written and read back is equal.
    /// </summary>
    [Fact]
    public void Error_RoundTrip_IsEqual()
    {
        // Arrange
        var error = RelayErrorMessage.From(new(RelayErrorCodes.KeyMismatch, "Pinned to another key."));

        // Act
        var ok = RelayMessageReader.TryReadError(RelayMessageWriter.Write(error), out var read, out _);

        // Assert
        ok.Should().BeTrue();
        read.Should().Be(error);
    }

    /// <summary>
    /// Verifies that a valid message of another type than the one expected is refused as unexpected.
    /// </summary>
    [Fact]
    public void TryReadRegister_HelloInstead_ReturnsUnexpectedMessage()
    {
        // Arrange
        var hello = RelayMessageWriter.Write(new RelayHello("relay.example.org", RelayEncoding.Encode(new byte[32])));

        // Act
        var ok = RelayMessageReader.TryReadRegister(hello, out var register, out var error);

        // Assert
        ok.Should().BeFalse();
        register.Should().BeNull();
        error!.Code.Should().Be(RelayErrorCodes.UnexpectedMessage);
    }

    /// <summary>
    /// Verifies that a registration with a missing, null, wrongly typed or duplicated field, or nested too deep, is malformed.
    /// </summary>
    /// <param name="json">The received text.</param>
    [Theory]
    [InlineData("""{"v":1,"type":"server.register","publicKey":"k","timestampMs":1,"signature":"s"}""")]
    [InlineData("""{"v":1,"type":"server.register","serverId":null,"publicKey":"k","timestampMs":1,"signature":"s"}""")]
    [InlineData("""{"v":1,"type":"server.register","serverId":"i","publicKey":"k","timestampMs":"1","signature":"s"}""")]
    [InlineData("""{"v":1,"type":"server.register","serverId":"i","publicKey":"k","timestampMs":1.5,"signature":"s"}""")]
    [InlineData("""{"v":1,"type":"server.register","serverId":"i","serverId":"j","publicKey":"k","timestampMs":1,"signature":"s"}""")]
    [InlineData("""{"v":1,"type":"server.register","type":"server.register","serverId":"i","publicKey":"k","timestampMs":1,"signature":"s"}""")]
    [InlineData("""{"v":1,"type":"server.register","serverId":"i","publicKey":"k","timestampMs":1,"signature":"s","x":[[[[[[[[[1]]]]]]]]]}""")]
    public void TryReadRegister_BadFields_ReturnsMalformed(string json)
    {
        // Act
        var ok = RelayMessageReader.TryReadRegister(Utf8(json), out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.Malformed);
    }

    /// <summary>
    /// Verifies that a welcome with a null entry, or without its list, is malformed.
    /// </summary>
    /// <param name="json">The received text.</param>
    [Theory]
    [InlineData("""{"v":1,"type":"relay.welcome"}""")]
    [InlineData("""{"v":1,"type":"relay.welcome","capabilities":null}""")]
    [InlineData("""{"v":1,"type":"relay.welcome","capabilities":"connection-help"}""")]
    public void TryReadWelcome_BadCapabilities_ReturnsMalformed(string json)
    {
        // Act
        var ok = RelayMessageReader.TryReadWelcome(Utf8(json), out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.Malformed);
    }

    /// <summary>
    /// Verifies that the typed readers keep the size cap of the envelope check.
    /// </summary>
    [Fact]
    public void TryReadClients_OverSizeCap_ReturnsTooLarge()
    {
        // Arrange
        var keys = string.Join(',', Enumerable.Repeat("\"" + new string('A', 43) + "\"", 60));
        var json = Utf8($$"""{"v":1,"type":"server.clients","add":[{{keys}}]}""");

        // Act
        var ok = RelayMessageReader.TryReadClients(json, out _, out var error);

        // Assert
        json.Length.Should().BeGreaterThan(RelayProtocol.MaxMessageBytes);
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.TooLarge);
    }

    /// <summary>
    /// Verifies that the largest allowed client-key change still fits the size cap, so a sender can always write it.
    /// </summary>
    [Fact]
    public void Write_LargestClientChange_FitsSizeCap()
    {
        // Arrange
        var keys = Enumerable.Range(0, RelayProtocol.MaxClientKeysPerMessage).Select(index => RelayEncoding.Encode(Enumerable.Repeat((byte)index, 32).ToArray())).ToArray();

        // Act
        var bytes = RelayMessageWriter.Write(new ServerClients(keys, null));

        // Assert
        bytes.Length.Should().BeLessThanOrEqualTo(RelayProtocol.MaxMessageBytes);
    }

    /// <summary>
    /// Verifies that random bytes and mutated valid messages never make a typed reader throw (parser fuzz check).
    /// </summary>
    [Fact]
    public void TypedReaders_RandomAndMutatedInput_NeverThrow()
    {
        // Arrange
        var random = new Random(4242);
        var valid = RelayMessageWriter.Write(new ServerRegister(Guid.CreateVersion7().ToString("D"), RelayEncoding.Encode(new byte[32]), 1, RelayEncoding.Encode(new byte[64])));
        var buffer = new byte[400];

        // Act
        var act = () =>
        {
            for (var round = 0; round < 3000; round++)
            {
                ReadOnlySpan<byte> input;
                if (round % 2 == 0)
                {
                    random.NextBytes(buffer);
                    input = buffer.AsSpan(0, random.Next(buffer.Length));
                }
                else
                {
                    var mutated = (byte[])valid.Clone();
                    mutated[random.Next(mutated.Length)] = (byte)random.Next(256);
                    input = mutated;
                }

                RelayMessageReader.TryReadHello(input, out _, out _);
                RelayMessageReader.TryReadRegister(input, out _, out _);
                RelayMessageReader.TryReadWelcome(input, out _, out _);
                RelayMessageReader.TryReadClients(input, out _, out _);
                RelayMessageReader.TryReadError(input, out _, out _);
            }
        };

        // Assert
        act.Should().NotThrow();
    }
}
