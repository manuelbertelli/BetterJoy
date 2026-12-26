using BetterJoy.Controller;
using BetterJoy.Hardware.SubCommand;
using System;
using Xunit;

namespace BetterJoy.Tests;

/// <summary>
/// Golden-byte tests for the 0x38 (SetHomeLight) payload encoder
/// (docs/home-led-battery-indicator/design.md §Wire protocol/Timings).
/// </summary>
public class HomeLightPayloadTests
{
    private static byte[] Encode(HomeLightPattern pattern, int intensityPercent)
    {
        Span<byte> buffer = stackalloc byte[HomeLightPayload.MaxLength];
        int length = HomeLightPayload.Write(new HomeLightState(pattern, intensityPercent), buffer);
        return buffer[..length].ToArray();
    }

    [Fact]
    public void Off_WritesDarkPayload()
    {
        Assert.Equal(new byte[] { 0x0F, 0x00, 0x00, 0x11 }, Encode(HomeLightPattern.Off, 100));
    }

    [Fact]
    public void Steady_AtFullIntensity_IsByteIdenticalToTheOldPayload()
    {
        Assert.Equal(new byte[] { 0x0F, 0xF0, 0xF0, 0x11 }, Encode(HomeLightPattern.Steady, 100));
    }

    [Fact]
    public void Steady_At40Percent_UsesTheIntensityNibble()
    {
        Assert.Equal(new byte[] { 0x0F, 0x60, 0x60, 0x11 }, Encode(HomeLightPattern.Steady, 40));
    }

    [Fact]
    public void Steady_Dim_DoesNotFlashFullBrightnessBeforeSettling()
    {
        // With 0 mini cycles the controller plays mini cycle 1 once and then
        // rests at the start intensity: both nibbles must carry the configured
        // intensity, or the ring flashes 100% for one 175 ms cycle first.
        var payload = Encode(HomeLightPattern.Steady, 40);

        Assert.Equal(0x60, payload[1]);
        Assert.Equal(0x60, payload[2]);
    }

    [Fact]
    public void BlinkSlow_AtFullIntensity_Uses8OnAnd2OffTicks()
    {
        // Count nibble 2 = two mini cycles (on + off) on this firmware; 1 gave solid on.
        Assert.Equal(new byte[] { 0x2F, 0xF0, 0xF0, 0x08, 0x02 }, Encode(HomeLightPattern.BlinkSlow, 100));
    }

    [Fact]
    public void BlinkFast_AtFullIntensity_IsFaster()
    {
        Assert.Equal(new byte[] { 0x28, 0xF0, 0xF0, 0x02, 0x02 }, Encode(HomeLightPattern.BlinkFast, 100));
    }

    [Fact]
    public void BlinkFast_At50Percent_UsesTheIntensityNibble()
    {
        Assert.Equal(new byte[] { 0x28, 0x80, 0x80, 0x02, 0x02 }, Encode(HomeLightPattern.BlinkFast, 50));
    }

    [Fact]
    public void Breathe_AtFullIntensity_UsesTheShortEasedInhaleAndLongSoftExhale()
    {
        // 10 chained mini cycles: 5-segment inhale (14 ticks, 1.4 s + 0.1 s hold)
        // with a steeper mid-slope, then a longer 5-segment exhale (24 ticks,
        // 2.4 s + 0.2 s hold) with a gentle tail. Base 100 ms; start is 0.
        Assert.Equal(new byte[]
        {
            0xA8, 0x00, 0x14, 0x20, 0x30, 0xBE, 0x40, 0x30, 0xFE, 0x21,
            0x40, 0xA4, 0x60, 0x60, 0x10, 0x50, 0x32,
        }, Encode(HomeLightPattern.Breathe, 100));
    }

    [Fact]
    public void Breathe_At40Percent_ScalesEverySegmentToTheIntensity()
    {
        Assert.Equal(new byte[]
        {
            0xA8, 0x00, 0x02, 0x20, 0x30, 0x46, 0x40, 0x30, 0x66, 0x21,
            0x40, 0x42, 0x60, 0x60, 0x00, 0x50, 0x32,
        }, Encode(HomeLightPattern.Breathe, 40));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-10, 0)]
    [InlineData(1, 0)]
    [InlineData(4, 1)]
    [InlineData(10, 2)]
    [InlineData(50, 8)]
    [InlineData(93, 14)]
    [InlineData(97, 15)]
    [InlineData(100, 15)]
    [InlineData(150, 15)]
    public void IntensityToNibble_MapsTheRangeTo0x0Through0xF(int percent, int expected)
    {
        Assert.Equal(expected, HomeLightPayload.IntensityToNibble(percent));
    }

    [Fact]
    public void IntensityToNibble_IsMonotonic()
    {
        int previous = HomeLightPayload.IntensityToNibble(0);

        for (int percent = 1; percent <= 100; percent++)
        {
            int current = HomeLightPayload.IntensityToNibble(percent);
            Assert.InRange(current, previous, 15);
            previous = current;
        }

        Assert.Equal(15, previous);
    }

    [Theory]
    [InlineData(HomeLightPattern.Off, 4)]
    [InlineData(HomeLightPattern.Steady, 4)]
    [InlineData(HomeLightPattern.BlinkSlow, 5)]
    [InlineData(HomeLightPattern.BlinkFast, 5)]
    [InlineData(HomeLightPattern.Breathe, 17)]
    public void Write_ReturnsThePatternLength(HomeLightPattern pattern, int expected)
    {
        Span<byte> buffer = stackalloc byte[HomeLightPayload.MaxLength];

        int length = HomeLightPayload.Write(new HomeLightState(pattern, 100), buffer);

        Assert.Equal(expected, length);
    }

    [Fact]
    public void Write_RejectsABufferThatIsTooSmall()
    {
        var buffer = new byte[16]; // Breathe needs 17 bytes (10 mini cycles)

        Assert.Throws<ArgumentException>(() =>
            HomeLightPayload.Write(new HomeLightState(HomeLightPattern.Breathe, 100), buffer));
    }

    [Fact]
    public void Write_RejectsAnUnknownPattern()
    {
        var buffer = new byte[HomeLightPayload.MaxLength];

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            HomeLightPayload.Write(new HomeLightState((HomeLightPattern)99, 100), buffer));
    }
}
