// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using Stratos.Sdk.Server;
using Stratos.MediaServer.Localization;

namespace Stratos.MediaServer.Status;

/// <summary>Renders the <c>/status</c> page (D-30): plain HTML with inline CSS, refreshed by the browser, nothing loaded from elsewhere (D-25).</summary>
internal static class StatusPage
{
    /// <summary>Renders the page.</summary>
    /// <param name="status">The status.</param>
    /// <param name="catalogue">The server's embedded language strings.</param>
    /// <param name="language">The selected language tag.</param>
    /// <returns>A small HTML document.</returns>
    public static string Render(ServerStatusDto status, MessageCatalogue catalogue, string language)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(catalogue);
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        string Text(string key) => catalogue.Find(language, key) ?? catalogue.Find(MessageCatalogue.Source, key) ?? key;
        var c = status.Counts;
        var rows = new (string Label, int Value)[]
        {
            (Text("statusPage.streams"), c.ActiveStreams),
            (Text("statusPage.transcodes"), c.Transcodes),
            (Text("statusPage.jobsRunning"), c.RunningJobs),
            (Text("statusPage.jobsQueued"), c.QueuedJobs),
            (Text("statusPage.jobsFailed"), c.FailedJobs),
            (Text("statusPage.outsideServices"), c.OutsideServicesOn),
        };
        var html = new System.Text.StringBuilder(2048);
        html.Append("<!doctype html><html lang=").Append(WebUtility.HtmlEncode(language)).Append("><meta charset=utf-8><meta name=viewport content=\"width=device-width,initial-scale=1\"><meta http-equiv=refresh content=10><title>")
            .Append(WebUtility.HtmlEncode(Text("statusPage.title"))).Append("</title>")
            .Append("<style>:root{color-scheme:light dark}body{font:1.25rem system-ui,sans-serif;margin:1rem auto;max-width:36rem;padding:0 1rem}")
            .Append("div.k{display:flex;justify-content:space-between;padding:.4rem 0;border-bottom:1px solid #8884}b{font-size:1.6rem}</style><h1>")
            .Append(WebUtility.HtmlEncode(Text("statusPage.title"))).Append("</h1>");
        foreach (var (label, value) in rows)
        {
            html.Append("<div class=k><span>").Append(WebUtility.HtmlEncode(label)).Append("</span><b>").Append(value.ToString(CultureInfo.InvariantCulture)).Append("</b></div>");
        }

        if (status.Details is { } details)
        {
            html.Append("<p>").Append(WebUtility.HtmlEncode(Text("statusPage.version"))).Append(' ').Append(WebUtility.HtmlEncode(details.Version)).Append(" · ")
                .Append(WebUtility.HtmlEncode(Text("statusPage.uptime").Replace("{minutes}", (details.UptimeMs / 60_000).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))).Append("</p>");
            AppendFreeSpace(html, Text("statusPage.dataFree"), details.DataFreeBytes);
            AppendFreeSpace(html, Text("statusPage.cacheFree"), details.CacheFreeBytes);
            foreach (var stream in details.Streams)
            {
                html.Append("<p>").Append(stream.Method).Append(' ').Append(stream.ItemId).Append(' ').Append(WebUtility.HtmlEncode(string.Join(", ", stream.Reasons))).Append("</p>");
            }
        }

        return html.Append("</html>").ToString();
    }

    private static void AppendFreeSpace(System.Text.StringBuilder html, string label, long? bytes)
    {
        if (bytes is { } value)
        {
            html.Append("<p>").Append(WebUtility.HtmlEncode(label)).Append(": ")
                .Append((value / 1_073_741_824d).ToString("N1", CultureInfo.InvariantCulture)).Append(" GB</p>");
        }
    }
}
