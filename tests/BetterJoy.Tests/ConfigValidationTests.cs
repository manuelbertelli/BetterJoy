using BetterJoy.Config;
using BetterJoy.Logging;
using System;
using System.Collections.Generic;
using System.Net;
using Xunit;
using static BetterJoy.Controller.Joycon;

namespace BetterJoy.Tests;

public class ConfigValidationTests
{
    private sealed class TestProgramConfig(Dictionary<string, string?> values)
        : ProgramConfig((ILogger)null!)
    {
        protected override string? GetSettingValue(string key)
        {
            return values.TryGetValue(key, out string? value) ? value : null;
        }
    }

    private sealed class TestControllerConfig(Dictionary<string, string?> values)
        : ControllerConfig((ILogger?)null)
    {
        protected override string? GetSettingValue(string key)
        {
            return values.TryGetValue(key, out string? value) ? value : null;
        }
    }

    [Fact]
    public void InvalidIp_Rejected_WithFallback()
    {
        var config = new TestProgramConfig(new Dictionary<string, string?> { ["IP"] = "not-an-ip" });

        var exception = Record.Exception(config.Update);

        Assert.Null(exception);
        Assert.Equal(IPAddress.Loopback, config.IP);
    }

    [Fact]
    public void InvalidEnum_Rejected_WithFallback()
    {
        var config = new TestControllerConfig(new Dictionary<string, string?> { ["SticksShape"] = "definitely-not-a-shape" });

        var exception = Record.Exception(config.Update);

        Assert.Null(exception);
        Assert.Equal(StickShape.Circle, config.SticksShape);
    }

    [Fact]
    public void InvalidOverflow_Rejected_WithFallback()
    {
        var config = new TestProgramConfig(new Dictionary<string, string?> { ["Port"] = "999999999999999999999999" });

        var exception = Record.Exception(config.Update);

        Assert.Null(exception);
        Assert.Equal(26760, config.Port);
    }

    [Theory]
    [InlineData("150", 100)]
    [InlineData("-5", 0)]
    [InlineData("0", 0)]
    [InlineData("40", 40)]
    public void HomeLEDIntensity_IsClampedToTheSupportedRange(string raw, int expected)
    {
        var config = new TestControllerConfig(new Dictionary<string, string?> { ["HomeLEDIntensity"] = raw });

        var exception = Record.Exception(config.Update);

        Assert.Null(exception);
        Assert.Equal(expected, config.HomeLEDIntensity);
    }

    [Fact]
    public void InvalidHomeLEDIntensity_FallsBackToTheDefault()
    {
        var config = new TestControllerConfig(new Dictionary<string, string?> { ["HomeLEDIntensity"] = "not-a-number" });

        var exception = Record.Exception(config.Update);

        Assert.Null(exception);
        Assert.Equal(100, config.HomeLEDIntensity);
    }

    [Fact]
    public void BatteryIndicatorEnabled_ParsesTheSetting()
    {
        var config = new TestControllerConfig(new Dictionary<string, string?> { ["BatteryIndicatorEnabled"] = "false" });

        config.Update();

        Assert.False(config.BatteryIndicatorEnabled);
    }
}
