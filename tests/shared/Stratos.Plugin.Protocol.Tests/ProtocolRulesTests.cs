// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Reflection;

namespace Stratos.Plugin.Protocol.Tests;

/// <summary>Rules for the protocol package as a whole: what it depends on, and that its contracts stay language-neutral.</summary>
public sealed class ProtocolRulesTests
{
    private static readonly string _protos = Path.Combine(AppContext.BaseDirectory, "protos");

    /// <summary>
    /// Verifies that the package depends only on the plugin contract, the SDK, the runtime and the two protocol
    /// libraries: no server internals, no GPL code, and no client or server gRPC stack forced on a worker.
    /// </summary>
    [Fact]
    public void References_Package_OnlyContractsRuntimeAndProtocolLibraries()
    {
        // Arrange
        string[] allowed =
        [
            "Stratos.Plugin.Abstractions", "Stratos.Sdk", "Google.Protobuf", "Grpc.Core.Api",
            "Microsoft.Extensions.Configuration.Abstractions", "Microsoft.Extensions.DependencyInjection.Abstractions",
        ];

        // Act
        var others = typeof(WorkerProtocol).Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => !allowed.Contains(name) && !name.StartsWith("System.", StringComparison.Ordinal) && name != "netstandard")
            .ToArray();

        // Assert
        others.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that the .proto files are language-neutral: proto3, a versioned package, no imports of well-known or
    /// language-specific types, and no option but the C# namespace (which other languages ignore).
    /// </summary>
    [Fact]
    public void ProtoFiles_All_AreLanguageNeutral()
    {
        // Arrange
        var files = Directory.GetFiles(_protos, "*.proto", SearchOption.AllDirectories);

        // Act
        var problems = files.SelectMany(file =>
        {
            var lines = File.ReadAllLines(file).Select(line => line.Trim()).Where(line => !line.StartsWith("//", StringComparison.Ordinal)).ToArray();
            var found = new List<string>();
            if (!lines.Contains("syntax = \"proto3\";")) { found.Add($"{Path.GetFileName(file)}: not proto3"); }
            if (!lines.Contains("package stratos.plugin.v1;")) { found.Add($"{Path.GetFileName(file)}: not in package stratos.plugin.v1"); }
            found.AddRange(lines.Where(line => line.StartsWith("import ", StringComparison.Ordinal)).Select(line => $"{Path.GetFileName(file)}: {line}"));
            found.AddRange(lines.Where(line => line.StartsWith("option ", StringComparison.Ordinal) && !line.StartsWith("option csharp_namespace", StringComparison.Ordinal))
                .Select(line => $"{Path.GetFileName(file)}: {line}"));
            return found;
        }).ToArray();

        // Assert
        files.Should().NotBeEmpty();
        problems.Should().BeEmpty();
    }

    /// <summary>Verifies that the generated services are the ones the documentation names, so the two cannot drift apart.</summary>
    [Fact]
    public void Services_Generated_MatchTheCapabilities()
    {
        // Act + Assert
        V1.PluginWorker.Descriptor.FullName.Should().Be("stratos.plugin.v1.PluginWorker");
        WorkerSession.CapabilityOf(V1.MetadataProvider.Descriptor.FullName).Should().Be(WorkerProtocol.MetadataProviderCapability);
        WorkerSession.CapabilityOf(V1.VideoMetadataEnricher.Descriptor.FullName).Should().Be(WorkerProtocol.VideoEnricherCapability);
        WorkerSession.CapabilityOf(V1.PluginWorker.Descriptor.FullName).Should().BeNull();
        typeof(WorkerProtocol).Assembly.GetExportedTypes().Should().Contain(type => type.Name == "PluginWorkerBase" && type.IsAbstract && type.GetCustomAttribute<Grpc.Core.BindServiceMethodAttribute>() != null);
    }
}
