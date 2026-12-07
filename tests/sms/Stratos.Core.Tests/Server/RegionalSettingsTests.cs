// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Server;
using Stratos.Sdk.Server;

namespace Stratos.Core.Tests.Server;

/// <summary>Tests the regional settings of the first-run wizard.</summary>
public sealed class RegionalSettingsTests
{
    /// <summary>Verifies that valid answers are kept as given and become one stored setting each, as JSON, enums in camel case.</summary>
    [Fact]
    public void Create_ValidAnswers_BecomeFourSettings()
    {
        // Act
        var result = RegionalSettings.Create("Europe/Zagreb", TimeFormat.TwelveHour, DateFormat.YearMonthDay, "hr");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.ToSettings().Should().Equal(
            new ServerSetting("server.timeZone", "\"Europe/Zagreb\""),
            new ServerSetting("server.timeFormat", "\"twelveHour\""),
            new ServerSetting("server.dateFormat", "\"yearMonthDay\""),
            new ServerSetting("server.language", "\"hr\""));
    }

    /// <summary>Verifies that <c>UTC</c> is accepted, as the one name without a region.</summary>
    [Fact]
    public void Create_Utc_IsAccepted() =>
        RegionalSettings.Create("UTC", TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "en-GB").IsSuccess.Should().BeTrue();

    /// <summary>Verifies that anything that is not a known IANA time zone is refused.</summary>
    /// <param name="timeZone">Missing, empty, unknown, an operating-system name, an abbreviation, and an over-long name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Europe/Atlantis")]
    [InlineData("Central European Standard Time")]
    [InlineData("CET")]
    [InlineData("Europe/Zagreb/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Create_UnknownTimeZone_ReturnsTimeZoneInvalid(string? timeZone) =>
        RegionalSettings.Create(timeZone, TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "hr").Error.Should().Be(RegionalSettingsErrors.TimeZoneInvalid);

    /// <summary>Verifies that the server language must be a language tag.</summary>
    /// <param name="language">Missing, a language name, upper case, and a tag with a space.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("Croatian")]
    [InlineData("HR")]
    [InlineData("en GB")]
    public void Create_LanguageThatIsNoTag_ReturnsLanguageInvalid(string? language) =>
        RegionalSettings.Create("UTC", TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, language).Error.Should().Be(RegionalSettingsErrors.LanguageInvalid);

    /// <summary>Verifies that a format value outside the enum, which only server code can produce, is a programming error.</summary>
    [Fact]
    public void Create_UndefinedFormat_Throws()
    {
        // Act
        var timeFormat = () => RegionalSettings.Create("UTC", (TimeFormat)99, DateFormat.DayMonthYear, "hr");
        var dateFormat = () => RegionalSettings.Create("UTC", TimeFormat.TwelveHour, (DateFormat)99, "hr");

        // Assert
        timeFormat.Should().Throw<ArgumentOutOfRangeException>();
        dateFormat.Should().Throw<ArgumentOutOfRangeException>();
    }
}
