// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Stratos.MediaServer.Tests.Auth;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>Recorded client route sets replayed against SMS, with response shapes from pinned Jellyfin 12.4.</summary>
public sealed class JellyfinReplayTests
{
    private const string SchemaHash = "02a6064916b7e08f1f1d8d7ffc1fb1c7623df0e378729fcd7fd353766868036e";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Replay the observed client flows; generated credentials and item IDs are substituted only at runtime.</summary>
    /// <param name="fixture">The sanitized route inventory for the named client version.</param>
    [Theory]
    [InlineData("tizen.json")]
    [InlineData("moonfin.json")]
    public async Task Replay_NamedClient_ResponsesMatchPinnedShapes(string fixture)
    {
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        using var flow = JsonDocument.Parse(ReadFixture(fixture));
        using var schema = ReadSchema();
        schema.RootElement.GetProperty("info").GetProperty("version").GetString().Should().Be("12.4.0");
        var client = flow.RootElement.GetProperty("client").GetString();
        var version = flow.RootElement.GetProperty("version").GetString();
        foreach (var step in flow.RootElement.GetProperty("requests").EnumerateArray())
        {
            var method = step.GetProperty("method").GetString() ?? throw new InvalidDataException("Missing method");
            var url = (step.GetProperty("url").GetString() ?? throw new InvalidDataException("Missing URL"))
                .Replace("{library}", host.Films.Id.ToString("N"))
                .Replace("{item}", host.Heat.Id.ToString("N"));
            using var request = new HttpRequestMessage(new HttpMethod(method), url);
            request.Headers.TryAddWithoutValidation("Authorization", $"MediaBrowser Client=\"{client}\", Version=\"{version}\", Device=\"replay\", DeviceId=\"fixture\", Token=\"{token}\"");
            if (step.GetProperty("body").ValueKind == JsonValueKind.String)
            {
                request.Content = new StringContent(step.GetProperty("body").GetString() ?? string.Empty, Encoding.UTF8, "application/json");
            }

            using var response = await host.Compat.SendAsync(request, Ct);
            ((int)response.StatusCode).Should().Be(200, $"{client} {method} {url}");
            using var actual = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
            var expected = schema.RootElement.GetProperty("paths")
                .GetProperty(step.GetProperty("openApiPath").GetString() ?? string.Empty)
                .GetProperty(method.ToLowerInvariant()).GetProperty("responses").GetProperty("200")
                .GetProperty("content").GetProperty("application/json").GetProperty("schema");
            JellyfinReplaySchema.Check(actual.RootElement, expected, schema.RootElement);
            foreach (var field in step.GetProperty("required").EnumerateArray())
            {
                actual.RootElement.TryGetProperty(field.GetString() ?? string.Empty, out _).Should().BeTrue($"{client} needs {field} from {url}");
            }
        }
    }

    /// <summary>Fixture inputs carry route templates, never recorded tokens, account identifiers or absolute servers.</summary>
    /// <param name="fixture">The fixture to inspect.</param>
    [Theory]
    [InlineData("tizen.json")]
    [InlineData("moonfin.json")]
    public void Fixture_Sanitized_HasNoCredentialsOrServerAddresses(string fixture)
    {
        var text = ReadFixture(fixture);
        text.Should().NotContainAny("api_key", "ApiKey", "Token=", "Password", "Username", "http://", "https://");
    }

    /// <summary>A wrong response property type fails validation, rather than silently accepting every JSON response.</summary>
    [Fact]
    public void Schema_WrongPropertyType_RejectsResponse()
    {
        using var schema = ReadSchema();
        using var wrong = JsonDocument.Parse("""{"TotalRecordCount":"two","Items":[],"StartIndex":0}""");
        var act = () => JellyfinReplaySchema.Check(wrong.RootElement, schema.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("BaseItemDtoQueryResult"), schema.RootElement);
        act.Should().Throw<Xunit.Sdk.XunitException>();
    }

    private static JsonDocument ReadSchema()
    {
        using var zipped = Resource("jellyfin-openapi-12.4.json.gz");
        using var unzip = new GZipStream(zipped, CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        unzip.CopyTo(bytes);
        Convert.ToHexStringLower(SHA256.HashData(bytes.ToArray())).Should().Be(SchemaHash);
        return JsonDocument.Parse(bytes.ToArray());
    }

    private static string ReadFixture(string name)
    {
        using var stream = Resource(name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static Stream Resource(string name) => typeof(JellyfinReplayTests).Assembly.GetManifestResourceStream(
        $"Stratos.MediaServer.Tests.Plugins.ReplayFixtures.{name}") ?? throw new InvalidDataException($"Missing replay resource {name}");
}
