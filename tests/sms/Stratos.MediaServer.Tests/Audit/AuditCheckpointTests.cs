// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Audit;
using Stratos.MediaServer.Cli;
using Stratos.MediaServer.Identity;

namespace Stratos.MediaServer.Tests.Audit;

/// <summary>
/// The host's part of AUD-02: checkpoints are signed with the key ring's <c>Checkpoint</c> key (not the token key), still verify
/// after a key change, and the admin commands <c>audit checkpoint</c> and <c>audit verify</c> work end to end.
/// </summary>
public sealed class AuditCheckpointTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies that after <c>keys activate &lt;id&gt; checkpoint</c> checkpoints are signed with that key while tokens keep the
    /// first key, and that a checkpoint signed before the change still verifies by its key ID.
    /// </summary>
    [Fact]
    public async Task Sign_CheckpointKeyActivated_UsesItAndOldCheckpointsStillVerify()
    {
        // Arrange
        using var first = TestHost.Create();
        var data = $"--Stratos:DataDir={first.DataDir}";
        var head = new AuditHead(7, new byte[AuditChain.HashLength], 0);
        var before = Sign(first, head);
        using var added = new StringWriter();
        (await CommandLine.RunAsync(["keys", "add", data], TextReader.Null, added, TextWriter.Null, interactive: false, Cancel)).Should().Be(0);
        var newKeyId = added.ToString().Split(' ')[2];
        (await CommandLine.RunAsync(["keys", "activate", newKeyId, "checkpoint", data], TextReader.Null, TextWriter.Null, TextWriter.Null, interactive: false, Cancel)).Should().Be(0);

        // Act
        using var second = TestHost.Create(data);
        using var app = second.Build();
        var signer = app.Services.GetRequiredService<IAuditSigner>();
        var identity = app.Services.GetRequiredService<IServerIdentity>();
        var after = AuditCheckpoints.Sign(Guid.CreateVersion7(), head, 2, signer);

        // Assert
        after.KeyId.Should().Be(newKeyId);
        identity.KeyIdFor(KeyPurpose.Token).Should().Be(before.KeyId).And.NotBe(newKeyId);
        after.Algorithm.Should().Be("EdDSA");
        signer.Verify(after.Algorithm, after.KeyId, AuditCheckpoints.SignedBytes(after), after.Signature).Should().BeTrue();
        signer.Verify(before.Algorithm, before.KeyId, AuditCheckpoints.SignedBytes(before), before.Signature).Should().BeTrue("the old key stays in the ring");
        signer.Verify(after.Algorithm, before.KeyId, AuditCheckpoints.SignedBytes(after), after.Signature).Should().BeFalse();
        signer.Verify(after.Algorithm, "0000000000000000", AuditCheckpoints.SignedBytes(after), after.Signature).Should().BeFalse();
        signer.Verify("HS256", after.KeyId, AuditCheckpoints.SignedBytes(after), after.Signature).Should().BeFalse();
    }

    /// <summary>
    /// Verifies the admin commands: <c>audit verify</c> passes on an intact trail and writes <c>audit.verify.run</c>,
    /// <c>audit checkpoint</c> writes a file, <c>audit verify --checkpoint</c> passes with it, and a forged file fails with exit code 1.
    /// </summary>
    [Fact]
    public async Task RunAsync_AuditCheckpointAndVerify_PassThenFailOnForgedFile()
    {
        // Arrange
        using var host = TestHost.Create();
        var data = $"--Stratos:DataDir={host.DataDir}";
        var file = Path.Combine(host.DataDir, "checkpoint.json");
        var forged = Path.Combine(host.DataDir, "forged.json");
        using var output = new StringWriter();
        using var error = new StringWriter();

        // Act
        var plain = await CommandLine.RunAsync(["audit", "verify", data], TextReader.Null, output, error, interactive: false, Cancel);
        var checkpoint = await CommandLine.RunAsync(["audit", "checkpoint", file, data], TextReader.Null, output, error, interactive: false, Cancel);
        var withFile = await CommandLine.RunAsync(["audit", "verify", "--checkpoint", file, data], TextReader.Null, output, error, interactive: false, Cancel);
        var json = JsonNode.Parse(await File.ReadAllTextAsync(file, Cancel))?.AsObject() ?? throw new InvalidOperationException("The file holds a JSON object.");
        var signature = (string?)json["signature"] ?? throw new InvalidOperationException("The file holds a signature.");
        json["seq"] = ((long?)json["seq"] ?? 0) + 5;
        await File.WriteAllTextAsync(forged, json.ToJsonString(), Cancel);
        var withForged = await CommandLine.RunAsync(["audit", "verify", "--checkpoint", forged, data], TextReader.Null, output, error, interactive: false, Cancel);
        var noFile = await CommandLine.RunAsync(["audit", "verify", "--checkpoint", Path.Combine(host.DataDir, "missing.json"), data], TextReader.Null, output, error, interactive: false, Cancel);
        using var app = host.Build();
        var entries = await app.Services.GetRequiredService<IAuditStore>().ReadPageAsync(0, 100, Cancel);

        // Assert
        (plain, checkpoint, withFile, withForged, noFile).Should().Be((0, 0, 0, 1, 1), error.ToString());
        output.ToString().Should().Contain("Audit trail intact").And.Contain("BROKEN").And.Contain("Keep a copy somewhere other than this server");
        entries.Where(entry => entry.Draft.EventType == AuditEventTypes.VerifyRun).Select(entry => entry.Draft.Result)
            .Should().Equal(AuditResult.Success, AuditResult.Success, AuditResult.Failure);
        entries.Should().OnlyContain(entry => entry.Draft.ActorKind == AuditActorKind.Cli && AuditChain.HashMatches(entry));
        output.ToString().Should().NotContain(signature, "verify never prints the signature");
    }

    private static AuditCheckpoint Sign(TestHost host, AuditHead head)
    {
        using var app = host.Build();
        return AuditCheckpoints.Sign(Guid.CreateVersion7(), head, 1, app.Services.GetRequiredService<IAuditSigner>());
    }
}
