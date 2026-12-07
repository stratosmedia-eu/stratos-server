// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;

namespace Stratos.MediaEngine.Running;

/// <summary>What <c>sme</c> wrote to its <c>SME_REPORT</c> file for one run: served by <c>sme</c> itself, or handed to FFmpeg (ENG-SME-01.2).</summary>
/// <param name="Served">Whether <c>sme</c> served the run itself (<c>mode</c> was <c>served</c> on every line).</param>
/// <param name="Family">The kind of work (<c>family</c>), or <see langword="null"/> when the report named none.</param>
/// <param name="Reason">Why it was handed to FFmpeg (<c>reason</c>), or <see langword="null"/>.</param>
internal sealed record SmeReport(bool Served, string? Family, string? Reason)
{
    /// <summary>Reads the report: one JSON object per line with <c>mode</c>, <c>family</c>, <c>reason</c>. Unreadable lines are ignored.</summary>
    /// <param name="text">The file's text.</param>
    /// <returns>The summary, or <see langword="null"/> when no line named a mode (an <c>sme</c> without reports, or a run that died early).</returns>
    public static SmeReport? Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string? family = null;
        string? reason = null;
        var any = false;
        var allServed = true;
        foreach (var line in text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                using var json = JsonDocument.Parse(line);
                if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty("mode", out var mode) || mode.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                any = true;
                var served = mode.GetString() == "served";
                allServed &= served;
                family ??= Read(json.RootElement, "family");
                if (!served)
                {
                    reason ??= Read(json.RootElement, "reason");
                }
            }
            catch (JsonException)
            {
                // A half-written last line: ignored.
            }
        }

        return any ? new SmeReport(allServed, family, reason) : null;
    }

    private static string? Read(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
