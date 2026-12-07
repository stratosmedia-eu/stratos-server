// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Stratos.Core.Results;
using Stratos.Sdk.Server;

namespace Stratos.Core.Server;

/// <summary>
/// The regional settings the first-run wizard asks for (DECISIONS.md D-16): the server's time zone, how it
/// writes times and dates, and its default language. A profile's own language wins over the server's.
/// </summary>
/// <remarks>Immutable; <see cref="Create"/> is the only way to get an instance, so the values are always valid.</remarks>
public sealed record RegionalSettings
{
    /// <summary>The setting key of the time zone.</summary>
    public const string TimeZoneKey = "server.timeZone";

    /// <summary>The setting key of the time format.</summary>
    public const string TimeFormatKey = "server.timeFormat";

    /// <summary>The setting key of the date format.</summary>
    public const string DateFormatKey = "server.dateFormat";

    /// <summary>The setting key of the server's default language.</summary>
    public const string LanguageKey = "server.language";

    private const int MaxTimeZoneLength = 64;

    private RegionalSettings(string timeZone, TimeFormat timeFormat, DateFormat dateFormat, string language)
    {
        TimeZone = timeZone;
        TimeFormat = timeFormat;
        DateFormat = dateFormat;
        Language = language;
    }

    /// <summary>Gets the server's time zone as an IANA name.</summary>
    public string TimeZone { get; }

    /// <summary>Gets whether times are written on the 12- or 24-hour clock.</summary>
    public TimeFormat TimeFormat { get; }

    /// <summary>Gets the order of day, month, and year.</summary>
    public DateFormat DateFormat { get; }

    /// <summary>Gets the server's default language as a language tag.</summary>
    public string Language { get; }

    /// <summary>Creates the settings from the wizard's answers.</summary>
    /// <param name="timeZone">The IANA name of the time zone (<c>Europe/Zagreb</c>); <c>UTC</c> is always known.</param>
    /// <param name="timeFormat">The 12- or 24-hour clock.</param>
    /// <param name="dateFormat">The order of day, month, and year.</param>
    /// <param name="language">The language tag (<c>hr</c>, <c>en-GB</c>).</param>
    /// <returns>
    /// The settings, or <see cref="RegionalSettingsErrors.TimeZoneInvalid"/> or <see cref="RegionalSettingsErrors.LanguageInvalid"/>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a format is not a defined value.</exception>
    public static Result<RegionalSettings> Create(string? timeZone, TimeFormat timeFormat, DateFormat dateFormat, string? language)
    {
        if (!Enum.IsDefined(timeFormat))
        {
            throw new ArgumentOutOfRangeException(nameof(timeFormat), timeFormat, "Unknown time format.");
        }

        if (!Enum.IsDefined(dateFormat))
        {
            throw new ArgumentOutOfRangeException(nameof(dateFormat), dateFormat, "Unknown date format.");
        }

        // An IANA name has a slash or is "UTC"; that keeps the operating system's own names (Windows ids) out of the database.
        if (timeZone is null
            || timeZone.Length > MaxTimeZoneLength
            || !(timeZone == "UTC" || timeZone.Contains('/', StringComparison.Ordinal))
            || !TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out _))
        {
            return RegionalSettingsErrors.TimeZoneInvalid;
        }

        return language is null || !DomainRules.IsLanguageTag(language)
            ? RegionalSettingsErrors.LanguageInvalid
            : new RegionalSettings(timeZone, timeFormat, dateFormat, language);
    }

    /// <summary>Converts the settings to the rows they are stored as.</summary>
    /// <returns>One setting per value; enum values in camel case, as on the API.</returns>
    public IReadOnlyList<ServerSetting> ToSettings() =>
    [
        new(TimeZoneKey, JsonSerializer.Serialize(TimeZone)),
        new(TimeFormatKey, JsonSerializer.Serialize(JsonNamingPolicy.CamelCase.ConvertName(TimeFormat.ToString()))),
        new(DateFormatKey, JsonSerializer.Serialize(JsonNamingPolicy.CamelCase.ConvertName(DateFormat.ToString()))),
        new(LanguageKey, JsonSerializer.Serialize(Language)),
    ];
}
