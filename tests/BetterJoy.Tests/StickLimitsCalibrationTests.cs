using BetterJoy.Hardware.Calibration;
using System;
using Xunit;

namespace BetterJoy.Tests;

public class StickLimitsCalibrationTests
{
    // Factory calibration bytes captured from the project's real Pro Controller
    // (see docs/latency-baseline.md). Decoded by hand with the reference
    // (dekuNukem/Nintendo_Switch_Reverse_Engineering, spi_flash_notes.md).
    private static readonly byte[] FactoryCalibration =
    [
        0xF4, 0x85, 0x64, 0x95, 0xD7, 0x78, 0x57, 0x56, 0x64, // left slot
        0xCE, 0x17, 0x7E, 0xF0, 0x95, 0x63, 0xE6, 0xC5, 0x5C, // right slot
    ];

    [Fact]
    public void LeftSlot_DecodesFromFactoryBytes()
    {
        var cal = StickLimitsCalibration.FromLeftStickCalibrationBytes(FactoryCalibration.AsSpan(0, 9));

        Assert.Equal(1524, cal.XMax);
        Assert.Equal(1608, cal.YMax);
        Assert.Equal(1941, cal.XCenter);
        Assert.Equal(1933, cal.YCenter);
        Assert.Equal(1623, cal.XMin);
        Assert.Equal(1605, cal.YMin);
    }

    [Fact]
    public void RightSlot_DecodesFromFactoryBytes()
    {
        var cal = StickLimitsCalibration.FromRightStickCalibrationBytes(FactoryCalibration.AsSpan(9, 9));

        // Right slot layout: [X center, Y center, X min-offset, Y min-offset, X max-offset, Y max-offset]
        Assert.Equal(1510, cal.XMax);
        Assert.Equal(1484, cal.YMax);
        Assert.Equal(1998, cal.XCenter);
        Assert.Equal(2017, cal.YCenter);
        Assert.Equal(1520, cal.XMin);
        Assert.Equal(1593, cal.YMin);
    }

    [Fact]
    public void LeftSlot_DecodesDekuNukemReferenceSample()
    {
        // dekuNukem sample: XMax 0x4F7, YMax 0x424, XCenter 0x79F, YCenter 0x8A0,
        // XMin 0x510, YMin 0x479, packed 6 x 12-bit into 9 bytes.
        byte[] bytes =
        [
            0xF7, 0x44, 0x42, 0x9F, 0x07, 0x8A, 0x10, 0x95, 0x47,
        ];

        var cal = StickLimitsCalibration.FromLeftStickCalibrationBytes(bytes);

        Assert.Equal(0x4F7, cal.XMax);
        Assert.Equal(0x424, cal.YMax);
        Assert.Equal(0x79F, cal.XCenter);
        Assert.Equal(0x8A0, cal.YCenter);
        Assert.Equal(0x510, cal.XMin);
        Assert.Equal(0x479, cal.YMin);
    }

    [Fact]
    public void DefaultCalibration_IsNeutral()
    {
        var cal = new StickLimitsCalibration();

        Assert.Equal(2048, cal.XMax);
        Assert.Equal(2048, cal.YMax);
        Assert.Equal(2048, cal.XCenter);
        Assert.Equal(2048, cal.YCenter);
        Assert.Equal(2048, cal.XMin);
        Assert.Equal(2048, cal.YMin);
    }

    [Fact]
    public void FromBytes_ZeroedBytes_DoesNotProduceNaN()
    {
        var cal = StickLimitsCalibration.FromLeftStickCalibrationBytes(new byte[9]);

        Assert.True(cal.XMax > 0);
        Assert.True(cal.YMax > 0);
        Assert.True(cal.XMin > 0);
        Assert.True(cal.YMin > 0);

        float dx = 0f - cal.XCenter;
        float dy = 0f - cal.YCenter;
        float normalizedX = dx / (dx > 0 ? cal.XMax : cal.XMin);
        float normalizedY = dy / (dy > 0 ? cal.YMax : cal.YMin);

        Assert.True(float.IsFinite(normalizedX));
        Assert.True(float.IsFinite(normalizedY));
    }
}
