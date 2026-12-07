// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stratos.Core.Storage;
using Stratos.MediaServer.Storage;

namespace Stratos.MediaServer.Tests.Storage;

/// <summary>
/// Tests for <see cref="ProtectedStorageCredentialStore"/>: credentials are encrypted on disk, come back
/// only on this server, and never show up in a log.
/// </summary>
public sealed class ProtectedStorageCredentialStoreTests
{
    private const string UserName = "media-reader-7Qx";
    private const string Password = "correct horse battery staple 9Zk";
    private const string Domain = "HOMELAN-4Tb";

    private static readonly StorageCredentials _credentials = new(UserName, Password, Domain);

    /// <summary>Verifies that stored credentials come back unchanged under their reference.</summary>
    [Fact]
    public async Task FindAsync_AfterSave_ReturnsTheCredentials()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = TestHost.Create();
        await using var app = host.Build();
        var store = app.Services.GetRequiredService<IStorageCredentialStore>();

        // Act
        var reference = await store.SaveAsync(_credentials, cancellationToken);
        var found = await store.FindAsync(reference, cancellationToken);

        // Assert
        found.Should().Be(_credentials);
        reference.Should().MatchRegex("^[0-9a-f]{32}$");
    }

    /// <summary>Verifies that the file on disk is encrypted: no user name, password, or domain in it, in any common encoding.</summary>
    [Fact]
    public async Task SaveAsync_Credentials_WritesAnEncryptedFile()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = TestHost.Create();
        await using var app = host.Build();
        var store = app.Services.GetRequiredService<IStorageCredentialStore>();

        // Act
        var reference = await store.SaveAsync(_credentials, cancellationToken);

        // Assert
        var path = Path.Combine(host.DataDir, ProtectedStorageCredentialStore.DirectoryName, reference + ".bin");
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        var asUtf8 = Encoding.UTF8.GetString(bytes);
        var asUtf16 = Encoding.Unicode.GetString(bytes);
        asUtf8.Should().NotContainAny(UserName, Password, Domain);
        asUtf16.Should().NotContainAny(UserName, Password, Domain);
        Directory.GetFiles(Path.GetDirectoryName(path)!).Should().ContainSingle("no temporary file is left behind");
    }

    /// <summary>Verifies that the folder and the file are for the account running the server only.</summary>
    [Fact]
    public async Task SaveAsync_OnUnix_RestrictsFolderAndFileToTheOwner()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no permission modes; the data directory's access list applies.");
            return;
        }

        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = TestHost.Create();
        await using var app = host.Build();
        var store = app.Services.GetRequiredService<IStorageCredentialStore>();

        // Act
        var reference = await store.SaveAsync(_credentials, cancellationToken);

        // Assert
        var directory = Path.Combine(host.DataDir, ProtectedStorageCredentialStore.DirectoryName);
        File.GetUnixFileMode(directory).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.GetUnixFileMode(Path.Combine(directory, reference + ".bin")).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    /// <summary>Verifies that two saves of the same credentials get two references, and that deleting one leaves the other.</summary>
    [Fact]
    public async Task DeleteAsync_OneOfTwoReferences_RemovesOnlyThatOne()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = TestHost.Create();
        await using var app = host.Build();
        var store = app.Services.GetRequiredService<IStorageCredentialStore>();
        var first = await store.SaveAsync(_credentials, cancellationToken);
        var second = await store.SaveAsync(_credentials, cancellationToken);

        // Act
        var deleted = await store.DeleteAsync(first, cancellationToken);
        var deletedAgain = await store.DeleteAsync(first, cancellationToken);

        // Assert
        first.Should().NotBe(second);
        deleted.Should().BeTrue();
        deletedAgain.Should().BeFalse();
        (await store.FindAsync(first, cancellationToken)).Should().BeNull();
        (await store.FindAsync(second, cancellationToken)).Should().Be(_credentials);
    }

    /// <summary>Verifies that a reference that is not one of the store's own never reaches the file system.</summary>
    /// <param name="reference">An unknown reference, a path, and other text that is not 32 hexadecimal digits.</param>
    [Theory]
    [InlineData("0199c1a0000070008000000000000010")]
    [InlineData("../identity/server")]
    [InlineData("..")]
    [InlineData("")]
    [InlineData("0199C1A0000070008000000000000010")]
    [InlineData("0199c1a0-0000-7000-8000-000000000010")]
    public async Task FindAndDelete_UnknownOrMalformedReference_ReturnNothing(string reference)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = TestHost.Create();
        await using var app = host.Build();
        var store = app.Services.GetRequiredService<IStorageCredentialStore>();
        await store.SaveAsync(_credentials, cancellationToken);

        // Act
        var found = await store.FindAsync(reference, cancellationToken);
        var deleted = await store.DeleteAsync(reference, cancellationToken);

        // Assert
        found.Should().BeNull();
        deleted.Should().BeFalse();
    }

    /// <summary>
    /// Verifies that credentials written by one server cannot be read by another: a copied file is useless
    /// without that server's key ring, and the failure is an error in the log, not an exception.
    /// </summary>
    [Fact]
    public async Task FindAsync_FileFromAnotherServer_ReturnsNullAndLogsAnError()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var firstHost = TestHost.Create();
        await using var firstApp = firstHost.Build();
        var reference = await firstApp.Services.GetRequiredService<IStorageCredentialStore>().SaveAsync(_credentials, cancellationToken);

        using var secondHost = TestHost.Create();
        using var logs = new CollectingLoggerProvider();
        secondHost.Builder.Logging.AddProvider(logs);
        await using var secondApp = secondHost.Build();
        var directory = Path.Combine(secondHost.DataDir, ProtectedStorageCredentialStore.DirectoryName);
        Directory.CreateDirectory(directory);
        File.Copy(
            Path.Combine(firstHost.DataDir, ProtectedStorageCredentialStore.DirectoryName, reference + ".bin"),
            Path.Combine(directory, reference + ".bin"));

        // Act
        var found = await secondApp.Services.GetRequiredService<IStorageCredentialStore>().FindAsync(reference, cancellationToken);

        // Assert
        found.Should().BeNull();
        logs.Entries.Should().Contain(entry => entry.Level == LogLevel.Error && entry.Message.Contains(reference));
    }

    /// <summary>Verifies that saving, reading, failing to read, and deleting credentials log references only: no user name, password, or domain at any level.</summary>
    [Fact]
    public async Task AllOperations_WithEveryLogLevelCaptured_LogNoSecret()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = TestHost.Create();
        using var logs = new CollectingLoggerProvider();
        host.Builder.Logging.AddProvider(logs).SetMinimumLevel(LogLevel.Trace);
        await using var app = host.Build();
        var store = app.Services.GetRequiredService<IStorageCredentialStore>();

        // Act
        var reference = await store.SaveAsync(_credentials, cancellationToken);
        await store.FindAsync(reference, cancellationToken);
        var path = Path.Combine(host.DataDir, ProtectedStorageCredentialStore.DirectoryName, reference + ".bin");
        await File.WriteAllBytesAsync(path, [1, 2, 3, 4], cancellationToken);
        var damaged = await store.FindAsync(reference, cancellationToken);
        await store.DeleteAsync(reference, cancellationToken);

        // Assert
        damaged.Should().BeNull();
        logs.Entries.Should().Contain(entry => entry.Message.Contains(reference), "the operations are logged by reference");
        logs.Entries.Select(entry => entry.Message + entry.Exception).Should().AllSatisfy(
            text => text.Should().NotContainAny(UserName, Password, Domain));
    }
}
