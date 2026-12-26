using BetterJoy.Config;
using BetterJoy.Logging;
using static BetterJoy.Controller.Joycon;
using Xunit;

namespace BetterJoy.Tests;

public class ControllerConfigTests
{
    [Fact]
    public void Defaults_MatchDocumentedValues()
    {
        var config = new ControllerConfig((ILogger?)null);

        Assert.Equal(160, config.LowFreq);
        Assert.Equal(320, config.HighFreq);
        Assert.True(config.EnableRumble);
        Assert.Equal(0.5f, config.RumbleStrength);
        Assert.True(config.ShowAsXInput);
        Assert.False(config.ShowAsDs4);
        Assert.Equal(0.15f, config.StickLeftDeadzone);
        Assert.Equal(0.15f, config.StickRightDeadzone);
        Assert.Equal(0.90f, config.StickLeftRange);
        Assert.Equal(0.90f, config.StickRightRange);
        Assert.Equal(StickShape.Circle, config.SticksShape);
        Assert.Equal(new float[] { 0.0f, 0.0f }, config.StickLeftAntiDeadzone);
        Assert.Equal(new float[] { 0.0f, 0.0f }, config.StickRightAntiDeadzone);
        Assert.Equal(0.05f, config.AHRSBeta);
        Assert.Equal(200f, config.ShakeDelay);
        Assert.False(config.ShakeInputEnabled);
        Assert.Equal(10f, config.ShakeSensitivity);
        Assert.True(config.ChangeOrientationDoubleClick);
        Assert.False(config.DragToggle);
        Assert.Equal("none", config.ExtraGyroFeature);
        Assert.Equal(400, config.GyroAnalogSensitivity);
        Assert.False(config.GyroAnalogSliders);
        Assert.True(config.GyroHoldToggle);
        Assert.False(config.GyroLeftHanded);
        Assert.Equal(new int[] { 1200, 800 }, config.GyroMouseSensitivity);
        Assert.Equal(1.5f, config.GyroStickReduction);
        Assert.Equal(new float[] { 40.0f, 10.0f }, config.GyroStickSensitivity);
        Assert.False(config.SwapAB);
        Assert.False(config.SwapXY);
        Assert.False(config.MinusToShare);
        Assert.True(config.HomeLEDOn);
        Assert.Equal(100, config.HomeLEDIntensity);
        Assert.True(config.BatteryIndicatorEnabled);
        Assert.Equal(5L, config.PowerOffInactivityMins);
        Assert.True(config.UseFilteredMotion);
        Assert.Equal(DebugType.None, config.DebugType);
        Assert.Equal(Orientation.None, config.DoNotRejoin);
        Assert.False(config.AutoPowerOff);
        Assert.True(config.AllowCalibration);

        // Inherited from the base Config type.
        Assert.True(config.ShowErrors);
    }

    [Fact]
    public void CopyConstructor_CopiesEveryField()
    {
        var source = CreateDistinctConfig();

        var copy = new ControllerConfig(source);

        AssertConfigEquals(source, copy);
    }

    [Fact]
    public void CopyConstructor_DeepCopiesArrayFields()
    {
        var source = CreateDistinctConfig();
        var copy = new ControllerConfig(source);

        source.StickLeftAntiDeadzone[0] = 99.0f;
        source.GyroMouseSensitivity[0] = 1;
        source.GyroStickSensitivity[1] = 2.0f;

        Assert.Equal(0.10f, copy.StickLeftAntiDeadzone[0]);
        Assert.Equal(900, copy.GyroMouseSensitivity[0]);
        Assert.Equal(30.0f, copy.GyroStickSensitivity[1]);
    }

    [Fact]
    public void Clone_ReturnsEqualButDistinctInstance()
    {
        var source = CreateDistinctConfig();

        var clone = source.Clone();

        Assert.NotSame(source, clone);
        AssertConfigEquals(source, clone);
    }

    private static ControllerConfig CreateDistinctConfig()
    {
        return new ControllerConfig((ILogger?)null)
        {
            LowFreq = 100,
            HighFreq = 200,
            EnableRumble = false,
            RumbleStrength = 0.9f,
            ShowAsXInput = false,
            ShowAsDs4 = true,
            StickLeftDeadzone = 0.20f,
            StickRightDeadzone = 0.25f,
            StickLeftRange = 0.80f,
            StickRightRange = 0.85f,
            SticksShape = StickShape.Square,
            StickLeftAntiDeadzone = [0.10f, 0.20f],
            StickRightAntiDeadzone = [0.30f, 0.40f],
            AHRSBeta = 0.10f,
            ShakeDelay = 150f,
            ShakeInputEnabled = true,
            ShakeSensitivity = 25f,
            ChangeOrientationDoubleClick = false,
            DragToggle = true,
            ExtraGyroFeature = "mouse",
            GyroAnalogSensitivity = 500,
            GyroAnalogSliders = true,
            GyroHoldToggle = false,
            GyroLeftHanded = true,
            GyroMouseSensitivity = [900, 600],
            GyroStickReduction = 2.0f,
            GyroStickSensitivity = [20.0f, 30.0f],
            SwapAB = true,
            SwapXY = true,
            MinusToShare = true,
            HomeLEDOn = false,
            HomeLEDIntensity = 60,
            BatteryIndicatorEnabled = false,
            PowerOffInactivityMins = 30L,
            UseFilteredMotion = false,
            DebugType = DebugType.Comms,
            DoNotRejoin = Orientation.Horizontal,
            AutoPowerOff = true,
            AllowCalibration = false,
            ShowErrors = false,
        };
    }

    private static void AssertConfigEquals(ControllerConfig expected, ControllerConfig actual)
    {
        Assert.Equal(expected.LowFreq, actual.LowFreq);
        Assert.Equal(expected.HighFreq, actual.HighFreq);
        Assert.Equal(expected.EnableRumble, actual.EnableRumble);
        Assert.Equal(expected.RumbleStrength, actual.RumbleStrength);
        Assert.Equal(expected.ShowAsXInput, actual.ShowAsXInput);
        Assert.Equal(expected.ShowAsDs4, actual.ShowAsDs4);
        Assert.Equal(expected.StickLeftDeadzone, actual.StickLeftDeadzone);
        Assert.Equal(expected.StickRightDeadzone, actual.StickRightDeadzone);
        Assert.Equal(expected.StickLeftRange, actual.StickLeftRange);
        Assert.Equal(expected.StickRightRange, actual.StickRightRange);
        Assert.Equal(expected.SticksShape, actual.SticksShape);
        Assert.Equal(expected.StickLeftAntiDeadzone, actual.StickLeftAntiDeadzone);
        Assert.Equal(expected.StickRightAntiDeadzone, actual.StickRightAntiDeadzone);
        Assert.Equal(expected.AHRSBeta, actual.AHRSBeta);
        Assert.Equal(expected.ShakeDelay, actual.ShakeDelay);
        Assert.Equal(expected.ShakeInputEnabled, actual.ShakeInputEnabled);
        Assert.Equal(expected.ShakeSensitivity, actual.ShakeSensitivity);
        Assert.Equal(expected.ChangeOrientationDoubleClick, actual.ChangeOrientationDoubleClick);
        Assert.Equal(expected.DragToggle, actual.DragToggle);
        Assert.Equal(expected.ExtraGyroFeature, actual.ExtraGyroFeature);
        Assert.Equal(expected.GyroAnalogSensitivity, actual.GyroAnalogSensitivity);
        Assert.Equal(expected.GyroAnalogSliders, actual.GyroAnalogSliders);
        Assert.Equal(expected.GyroHoldToggle, actual.GyroHoldToggle);
        Assert.Equal(expected.GyroLeftHanded, actual.GyroLeftHanded);
        Assert.Equal(expected.GyroMouseSensitivity, actual.GyroMouseSensitivity);
        Assert.Equal(expected.GyroStickReduction, actual.GyroStickReduction);
        Assert.Equal(expected.GyroStickSensitivity, actual.GyroStickSensitivity);
        Assert.Equal(expected.SwapAB, actual.SwapAB);
        Assert.Equal(expected.SwapXY, actual.SwapXY);
        Assert.Equal(expected.MinusToShare, actual.MinusToShare);
        Assert.Equal(expected.HomeLEDOn, actual.HomeLEDOn);
        Assert.Equal(expected.HomeLEDIntensity, actual.HomeLEDIntensity);
        Assert.Equal(expected.BatteryIndicatorEnabled, actual.BatteryIndicatorEnabled);
        Assert.Equal(expected.PowerOffInactivityMins, actual.PowerOffInactivityMins);
        Assert.Equal(expected.UseFilteredMotion, actual.UseFilteredMotion);
        Assert.Equal(expected.DebugType, actual.DebugType);
        Assert.Equal(expected.DoNotRejoin, actual.DoNotRejoin);
        Assert.Equal(expected.AutoPowerOff, actual.AutoPowerOff);
        Assert.Equal(expected.AllowCalibration, actual.AllowCalibration);
        Assert.Equal(expected.ShowErrors, actual.ShowErrors);
    }
}
