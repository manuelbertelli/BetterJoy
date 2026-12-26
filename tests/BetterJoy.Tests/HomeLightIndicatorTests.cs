using BetterJoy.Controller;
using BetterJoy.Hardware.SubCommand;
using System.Collections.Generic;
using Xunit;

namespace BetterJoy.Tests;

/// <summary>
/// Policy tests for <see cref="HomeLightIndicator"/>: every row of the truth
/// table in docs/home-led-battery-indicator/design.md, plus the edge cases.
/// </summary>
public class HomeLightIndicatorTests
{
    public static IEnumerable<object[]> TruthTable()
    {
        // Row 1: the master switch off wins over everything.
        yield return [false, 100, false, true, BatteryLevel.Full, HomeLightPattern.Off];
        yield return [false, 100, true, true, BatteryLevel.Critical, HomeLightPattern.Off];

        // Row 2: intensity 0 is equivalent to off (also beats charging).
        yield return [true, 0, false, true, BatteryLevel.Full, HomeLightPattern.Off];
        yield return [true, 0, true, true, BatteryLevel.Critical, HomeLightPattern.Off];

        // Row 3: charging breathes regardless of the battery indicator toggle
        // and of the battery level. The charging bit is the authoritative
        // signal; the controller reports level "Full" while host-powered on
        // USB even when it is still charging, so level must not end the breathe.
        yield return [true, 100, true, true, BatteryLevel.Critical, HomeLightPattern.Breathe];
        yield return [true, 100, true, true, BatteryLevel.Low, HomeLightPattern.Breathe];
        yield return [true, 100, true, true, BatteryLevel.Full, HomeLightPattern.Breathe];
        yield return [true, 60, true, false, BatteryLevel.Critical, HomeLightPattern.Breathe];
        yield return [true, 60, true, false, BatteryLevel.Full, HomeLightPattern.Breathe];

        // Row 4: critical (not charging) blinks fast.
        yield return [true, 100, false, true, BatteryLevel.Critical, HomeLightPattern.BlinkFast];

        // Row 5: low (not charging) blinks slow.
        yield return [true, 100, false, true, BatteryLevel.Low, HomeLightPattern.BlinkSlow];

        // Row 6: medium / full / unknown / empty are steady.
        yield return [true, 100, false, true, BatteryLevel.Medium, HomeLightPattern.Steady];
        yield return [true, 100, false, true, BatteryLevel.Full, HomeLightPattern.Steady];
        yield return [true, 100, false, true, BatteryLevel.Unknown, HomeLightPattern.Steady];
        yield return [true, 100, false, true, BatteryLevel.Empty, HomeLightPattern.Steady];

        // Row 7: indicator disabled keeps the steady light at every level.
        yield return [true, 100, false, false, BatteryLevel.Critical, HomeLightPattern.Steady];
        yield return [true, 100, false, false, BatteryLevel.Low, HomeLightPattern.Steady];
        yield return [true, 100, false, false, BatteryLevel.Unknown, HomeLightPattern.Steady];
    }

    [Theory]
    [MemberData(nameof(TruthTable))]
    public void Compute_MatchesTheTruthTable(bool enabled, int intensity, bool charging, bool indicatorEnabled,
        BatteryLevel battery, HomeLightPattern expected)
    {
        var settings = new HomeLightSettings(enabled, intensity, indicatorEnabled);

        var state = HomeLightIndicator.Compute(settings, battery, charging);

        Assert.Equal(expected, state.Pattern);
    }

    [Theory]
    [InlineData(BatteryLevel.Critical)]
    [InlineData(BatteryLevel.Low)]
    [InlineData(BatteryLevel.Full)]
    [InlineData(BatteryLevel.Unknown)]
    public void Compute_PreservesIntensity_ForNonOffPatterns(BatteryLevel battery)
    {
        var settings = new HomeLightSettings(true, 40, true);

        var state = HomeLightIndicator.Compute(settings, battery, charging: battery == BatteryLevel.Critical);

        Assert.Equal(40, state.IntensityPercent);
    }

    [Fact]
    public void Compute_OffState_HasZeroIntensity_SoIntensityChangesDoNotRewakeTheOffPattern()
    {
        var offFromSwitch = HomeLightIndicator.Compute(new HomeLightSettings(false, 100, true), BatteryLevel.Full, false);
        var offFromIntensity = HomeLightIndicator.Compute(new HomeLightSettings(true, 0, true), BatteryLevel.Full, false);
        var offAtOtherIntensity = HomeLightIndicator.Compute(new HomeLightSettings(true, 0, true), BatteryLevel.Full, false);

        Assert.Equal(new HomeLightState(HomeLightPattern.Off, 0), offFromSwitch);
        Assert.Equal(offFromSwitch, offFromIntensity);
        Assert.Equal(offFromIntensity, offAtOtherIntensity);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(150, 100)]
    [InlineData(100, 100)]
    public void Compute_ClampsIntensityToTheSupportedRange(int input, int expected)
    {
        var state = HomeLightIndicator.Compute(new HomeLightSettings(true, input, true), BatteryLevel.Full, false);

        Assert.Equal(expected == 0 ? HomeLightPattern.Off : HomeLightPattern.Steady, state.Pattern);
        Assert.Equal(expected, state.IntensityPercent);
    }

    [Fact]
    public void Compute_DefaultSettings_SteadyAt100()
    {
        var state = HomeLightIndicator.Compute(new HomeLightSettings(true, 100, true), BatteryLevel.Full, false);

        Assert.Equal(new HomeLightState(HomeLightPattern.Steady, 100), state);
    }
}
