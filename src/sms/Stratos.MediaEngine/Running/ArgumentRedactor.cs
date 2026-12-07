// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;

namespace Stratos.MediaEngine.Running;

/// <summary>
/// Turns an FFmpeg argument list into a log-safe line (D12): every input and output path or URL is replaced by a placeholder,
/// an output keeps its extension, a loopback share URL keeps its scheme and host shape, and metadata values (which can carry
/// titles) are dropped. Option names, option order and option values stay exactly as they were, so the line shows what ran.
/// </summary>
internal static partial class ArgumentRedactor
{
    private const string InputPlaceholder = "<input>";
    private const string OutputPlaceholder = "<output>";
    private const string PathPlaceholder = "<path>";
    private const string UrlPlaceholder = "<url>";
    private const string MetadataPlaceholder = "<metadata>";

    /// <summary>Redacts an argument list for the log.</summary>
    /// <param name="arguments">The arguments as they were passed to the engine.</param>
    /// <returns>The arguments joined by spaces, with every path and URL replaced.</returns>
    public static string Redact(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var redacted = new List<string>(arguments.Count);
        for (var i = 0; i < arguments.Count; i++)
        {
            var argument = arguments[i];
            var previous = i > 0 ? arguments[i - 1] : string.Empty;
            if (previous == "-i")
            {
                redacted.Add(Source(argument));
            }
            else if (previous.StartsWith("-metadata", StringComparison.Ordinal))
            {
                redacted.Add(MetadataPlaceholder);
            }
            else if (i == arguments.Count - 1 && !argument.StartsWith('-') && !IsKeptValue(argument))
            {
                redacted.Add(Output(argument));
            }
            else if (argument.StartsWith('-') || IsKeptValue(argument))
            {
                redacted.Add(argument);
            }
            else if (IsUrl(argument))
            {
                redacted.Add(Source(argument));
            }
            else if (IsPath(argument))
            {
                redacted.Add(PathPlaceholder);
            }
            else
            {
                redacted.Add(argument);
            }
        }

        return string.Join(' ', redacted);
    }

    // A value that is none of a path, a URL, or an output: pipes and a lone dash, and option values such as a frame rate.
    private static bool IsKeptValue(string value) =>
        value is "-" || value.StartsWith("pipe:", StringComparison.Ordinal) || RatioPattern().IsMatch(value);

    private static bool IsUrl(string value) => UrlPattern().IsMatch(value);

    private static bool IsLoopbackUrl(string value) => LoopbackPattern().IsMatch(value);

    // A path has a separator. An option that does not start with a dash and has none is a name, and is kept.
    private static bool IsPath(string value) => value.Contains('/') || value.Contains('\\');

    private static string Source(string value)
    {
        if (IsLoopbackUrl(value))
        {
            var scheme = value.StartsWith("https", StringComparison.Ordinal) ? "https" : "http";
            return $"{scheme}://127.0.0.1:<port>/<path>";
        }

        if (IsUrl(value))
        {
            return UrlPlaceholder;
        }

        return InputPlaceholder;
    }

    private static string Output(string value)
    {
        if (IsLoopbackUrl(value) || IsUrl(value))
        {
            return Source(value);
        }

        var slash = Math.Max(value.LastIndexOf('/'), value.LastIndexOf('\\'));
        var dot = value.LastIndexOf('.');
        var extension = dot > slash && dot >= 0 ? value[dot..] : string.Empty;
        return ExtensionPattern().IsMatch(extension) ? OutputPlaceholder + extension : OutputPlaceholder;
    }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.\-]*://", RegexOptions.CultureInvariant)]
    private static partial Regex UrlPattern();

    [GeneratedRegex(@"^https?://127\.0\.0\.1:\d+(/|$)", RegexOptions.CultureInvariant)]
    private static partial Regex LoopbackPattern();

    [GeneratedRegex(@"^\d+/\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex RatioPattern();

    [GeneratedRegex(@"^\.[A-Za-z0-9]{1,8}$", RegexOptions.CultureInvariant)]
    private static partial Regex ExtensionPattern();
}
