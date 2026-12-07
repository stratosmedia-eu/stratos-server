// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Stratos.MediaServer.Tests.Logging;

/// <summary>Tests the Serilog setup: a rolling JSON file in the log directory.</summary>
public sealed class LoggingTests
{
    private static readonly Action<ILogger, int, Exception?> ScanFinished =
        LoggerMessage.Define<int>(LogLevel.Warning, new EventId(1), "scan finished with {Count} items");

    /// <summary>Verifies that a logged message ends up in the log directory as one JSON object per line.</summary>
    [Fact]
    public async Task Log_Message_IsWrittenAsJsonToTheLogDir()
    {
        // Arrange
        using var host = TestHost.Create();
        var logDir = Path.Combine(host.DataDir, "logs");
        await using (var app = host.Build())
        {
            var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Tests.Logging");

            // Act
            ScanFinished(logger, 42, null);
        }

        // Assert (disposing the host flushed the file)
        var file = Directory.GetFiles(logDir, "stratos-*.log").Should().ContainSingle().Subject;
        var lines = await File.ReadAllLinesAsync(file, TestContext.Current.CancellationToken);
        var entry = lines.Select(line => JsonDocument.Parse(line).RootElement)
            .Single(element => element.TryGetProperty("@mt", out var template) && template.GetString() == "scan finished with {Count} items");
        entry.GetProperty("Count").GetInt32().Should().Be(42);
        entry.GetProperty("SourceContext").GetString().Should().Be("Tests.Logging");
    }
}
