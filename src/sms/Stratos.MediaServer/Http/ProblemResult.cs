// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using Stratos.Core.Results;
using Stratos.MediaServer.Localization;

namespace Stratos.MediaServer.Http;

/// <summary>
/// An RFC 9457 Problem Details response (<c>application/problem+json</c>) with the trace id of the request,
/// so a report from a client can be matched with the server's log.
/// </summary>
/// <param name="Status">The HTTP status code.</param>
/// <param name="Type">The problem type URI, one of the SDK's <c>ProblemTypes</c>.</param>
/// <param name="Title">The short, fixed summary of the problem type.</param>
/// <param name="Detail">The explanation for this occurrence; never a stack trace or an exception message.</param>
/// <param name="Code">The stable error code (<c>library.notFound</c>), or <see langword="null"/> when there is none.</param>
/// <param name="Errors">Per-field messages for a validation problem, keyed by the JSON property name.</param>
/// <param name="Extensions">Further members for the body (<c>itemsToRemove</c>), keyed by their JSON name.</param>
/// <param name="Kind">The kind of the error, or <see langword="null"/> for a response that does not come from an error; with <paramref name="Code"/> it lets the response speak the language of the request.</param>
internal sealed record ProblemResult(
    int Status,
    string Type,
    string Title,
    string? Detail = null,
    string? Code = null,
    IReadOnlyDictionary<string, string[]>? Errors = null,
    IReadOnlyDictionary<string, object>? Extensions = null,
    ErrorKind? Kind = null) : IResult
{
    /// <summary>Creates the response for an expected failure.</summary>
    /// <param name="error">The error of a failed <c>Result</c>.</param>
    /// <returns>The response.</returns>
    public static ProblemResult From(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return new ProblemResult(
            error.Kind.ToStatusCode(),
            error.Kind.ToProblemType(),
            error.Kind.ToTitle(),
            error.Message,
            error.Code,
            Extensions: error.Extensions,
            Kind: error.Kind);
    }

    /// <summary>Creates a 400 response that lists what is wrong with each field.</summary>
    /// <param name="errors">The messages per field; must not be empty.</param>
    /// <returns>The response.</returns>
    public static ProblemResult Validation(IReadOnlyDictionary<string, string[]> errors) =>
        new(
            StatusCodes.Status400BadRequest,
            ProblemTypeMap.Validation,
            ErrorKind.Validation.ToTitle(),
            "One or more fields are not valid.",
            Errors: errors);

    /// <inheritdoc/>
    public Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var title = Title;
        var detail = Detail;
        if (Kind is { } kind && httpContext.RequestServices.GetService<ErrorLocalizer>() is { } localizer)
        {
            // I18N-04: the title and the explanation follow Accept-Language; the code and the type never do.
            var language = localizer.GetLanguage(httpContext.Request.Headers.AcceptLanguage.ToString());
            title = localizer.Title(language, kind) ?? title;
            detail = Code is null ? detail : localizer.Detail(language, Code, Extensions) ?? detail;
            httpContext.Response.Headers.Vary = "Accept-Language";
            if (!language.Equals(MessageCatalogue.Source, StringComparison.OrdinalIgnoreCase))
            {
                httpContext.Response.Headers.ContentLanguage = language;
            }
        }

        var extensions = new Dictionary<string, object?> { ["traceId"] = GetTraceId(httpContext) };
        if (Code is not null)
        {
            extensions["code"] = Code;
        }

        foreach (var (name, value) in Extensions ?? new Dictionary<string, object>())
        {
            extensions[name] = value;
        }

        IResult result = Errors is null
            ? Results.Problem(detail, instance: null, Status, title, Type, extensions)
            : Results.ValidationProblem(
                Errors.ToDictionary(pair => pair.Key, pair => pair.Value),
                detail,
                instance: null,
                Status,
                title,
                Type,
                extensions);
        return result.ExecuteAsync(httpContext);
    }

    /// <summary>Gets the id that identifies the request in the logs: the W3C trace id when there is one.</summary>
    /// <param name="httpContext">The request.</param>
    /// <returns>The trace id.</returns>
    public static string GetTraceId(HttpContext httpContext) =>
        Activity.Current?.Id ?? httpContext.TraceIdentifier;
}
