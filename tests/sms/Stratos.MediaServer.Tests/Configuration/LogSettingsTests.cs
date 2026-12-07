// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.Tests.Configuration;

/// <summary>The log retention settings (D-40): 30 days and 2 MB per file by default, both validated.</summary>
public sealed class LogSettingsTests
{
    /// <summary>Verifies the defaults.</summary>
    [Fact]
    public void Defaults_AreThirtyDaysAndTwoMegabytes()
    {
        var options = new StratosOptions();

        options.LogRetainDays.Should().Be(30);
        options.LogMaxFileMegabytes.Should().Be(2);
        new StratosOptionsSetup().Validate(null, options).Succeeded.Should().BeTrue();
    }

    /// <summary>Verifies that values outside the allowed ranges are refused with the setting's name.</summary>
    /// <param name="days">The retention in days.</param>
    /// <param name="megabytes">The file size in megabytes.</param>
    /// <param name="name">The setting that must be named.</param>
    [Theory]
    [InlineData(0, 2, "Stratos:LogRetainDays")]
    [InlineData(366, 2, "Stratos:LogRetainDays")]
    [InlineData(30, 0, "Stratos:LogMaxFileMegabytes")]
    [InlineData(30, 101, "Stratos:LogMaxFileMegabytes")]
    public void Validate_OutOfRange_NamesTheSetting(int days, int megabytes, string name)
    {
        var result = new StratosOptionsSetup().Validate(null, new StratosOptions { LogRetainDays = days, LogMaxFileMegabytes = megabytes });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain(name);
    }
}
