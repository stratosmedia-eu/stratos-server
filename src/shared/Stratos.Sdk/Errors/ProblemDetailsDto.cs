// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stratos.Sdk.Errors;

/// <summary>
/// The body of every error response of the Stratos API: RFC 9457 Problem Details.
/// </summary>
/// <param name="Type">
/// A URI that identifies the kind of problem. One of <see cref="ProblemTypes"/>;
/// <see cref="ProblemTypes.AboutBlank"/> when the response did not send one.
/// </param>
/// <param name="Title">A short summary of the problem kind, for people. The same for every occurrence.</param>
/// <param name="Status">The HTTP status code of the response.</param>
/// <param name="Detail">An explanation of this particular occurrence, for people.</param>
/// <param name="Instance">A URI reference that identifies this particular occurrence.</param>
/// <param name="TraceId">The W3C trace ID of the request, to find it in the server log.</param>
/// <param name="Errors">
/// For <see cref="ProblemTypes.Validation"/>: the messages per field. The key is the field's JSON
/// name (camelCase, dotted for nested fields); an empty key holds messages about the request as a whole.
/// </param>
/// <remarks>
/// <para>Sent with the media type <see cref="ContentType"/> (<c>application/problem+json</c>).</para>
/// <para>Error catalog (the constants of <see cref="ProblemTypes"/>):</para>
/// <list type="table">
/// <listheader><term>Type URI</term><description>Status and meaning</description></listheader>
/// <item><term><c>https://stratosmedia.eu/errors/validation</c></term><description>400. Invalid input; see <see cref="Errors"/>.</description></item>
/// <item><term><c>https://stratosmedia.eu/errors/unauthorized</c></term><description>401. Missing, invalid, expired, or revoked token.</description></item>
/// <item><term><c>https://stratosmedia.eu/errors/forbidden</c></term><description>403. Signed in, but not allowed.</description></item>
/// <item><term><c>https://stratosmedia.eu/errors/not-found</c></term><description>404. Does not exist, or is not visible to this profile.</description></item>
/// <item><term><c>https://stratosmedia.eu/errors/conflict</c></term><description>409. Conflicts with the current state.</description></item>
/// <item><term><c>https://stratosmedia.eu/errors/rate-limited</c></term><description>429. Too many requests.</description></item>
/// <item><term><c>https://stratosmedia.eu/errors/internal</c></term><description>500. Unexpected server error.</description></item>
/// <item><term><c>https://stratosmedia.eu/errors/unavailable</c></term><description>503. Temporarily unavailable.</description></item>
/// </list>
/// <para>
/// A client must accept type URIs it does not know and fall back to <see cref="Status"/>.
/// </para>
/// </remarks>
public sealed record ProblemDetailsDto(
    string Type = ProblemTypes.AboutBlank,
    string? Title = null,
    int? Status = null,
    string? Detail = null,
    string? Instance = null,
    string? TraceId = null,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? Errors = null)
{
    /// <summary>The media type of a Problem Details response body.</summary>
    public const string ContentType = "application/problem+json";

    /// <summary>
    /// Extension members this SDK version does not know. They are kept when the problem is read and
    /// written again.
    /// </summary>
    /// <remarks>
    /// It has a setter, unlike the rest of the record, because System.Text.Json cannot fill an
    /// extension data property through a constructor or an <c>init</c> accessor.
    /// </remarks>
    [JsonExtensionData]
    public IDictionary<string, JsonElement>? Extensions { get; set; }
}
