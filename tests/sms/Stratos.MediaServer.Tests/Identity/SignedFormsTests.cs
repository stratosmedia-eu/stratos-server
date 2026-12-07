// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Audit;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Streaming;
using Stratos.Sdk;

namespace Stratos.MediaServer.Tests.Identity;

/// <summary>
/// The server's signed forms start differently, so a signature made for one can never verify as another (AUD-02c.3: the
/// key purpose is not checked on verification, see the remarks of <c>IServerIdentity.Verify</c>).
/// </summary>
public sealed class SignedFormsTests
{
    /// <summary>Verifies the three prefixes: a JWT's signing input, a stream token's signed bytes, and an audit checkpoint's.</summary>
    [Fact]
    public async Task SignedForms_AllKinds_StartWithTheirOwnPrefix()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        var issuer = running.App.Services.GetRequiredService<IAccessTokenIssuer>();

        // Act
        var jwt = issuer.Issue(new AccessTokenRequest(Guid.CreateVersion7(), null, UserRole.Viewer, Guid.CreateVersion7(), SecondFactor: false)).Token;
        var jwtSigningInput = jwt[..jwt.LastIndexOf('.')];
        var stream = Encoding.ASCII.GetString(StreamTokenFormat.Domain);
        var checkpoint = Encoding.UTF8.GetString(AuditCheckpoints.SignedBytes(1, new byte[32], 0, Guid.CreateVersion7(), AuditCheckpoints.SchemaVersion, 0, "EdDSA", "0123456789abcdef"));

        // Assert
        jwtSigningInput.Should().StartWith("eyJ");
        stream.Should().Be("stratos-stream-token\n");
        checkpoint.Should().StartWith("{").And.Contain("\"type\":\"" + AuditCheckpoints.TypeName + "\"");
    }
}
