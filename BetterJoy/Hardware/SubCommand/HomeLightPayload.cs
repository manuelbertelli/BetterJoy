using BetterJoy.Controller;
using System;

namespace BetterJoy.Hardware.SubCommand;

/// <summary>
/// Pure encoder for subcommand 0x38 (SetHomeLight). The controller loops the
/// pattern autonomously; see design.md §Wire protocol for the byte layout.
/// </summary>
public static class HomeLightPayload
{
    /// <summary>Longest payload (Breathe): 0x38 takes up to 15 mini cycles = 25 bytes.</summary>
    public const int MaxLength = 25;

    private const byte GlobalMiniCycleDuration = 0x0F; // ~187.5 ms per tick
    private const byte RepeatForever = 0x00;

    // Blink timing in global-duration units (design.md §Timings). The Breathe
    // shape (frame table, base duration, easing) lives in HomeLightChoreography.
    private const byte BlinkSlowBaseDuration = 0x0F; // ~187.5 ms per tick
    private const byte BlinkSlowOnTicks = 0x08;      // ~1.5 s on
    private const byte BlinkSlowOffTicks = 0x02;     // ~375 ms off
    // Fast blink: a 1-tick hold stays solid on this firmware (the reference's
    // "x0=x1=x1" minimum); 2 ticks renders. 2/2 at base 0x8 = 200 ms on/off.
    private const byte BlinkFastBaseDuration = 0x08; // ~100 ms per tick
    private const byte BlinkFastOnTicks = 0x02;      // ~200 ms on
    private const byte BlinkFastOffTicks = 0x02;     // ~200 ms off

    /// <summary>Maps a 0–100 intensity percentage to the 0x0–0xF wire nibble.</summary>
    public static int IntensityToNibble(int intensityPercent)
    {
        if (intensityPercent <= 0)
        {
            return 0;
        }

        if (intensityPercent >= 100)
        {
            return 0x0F;
        }

        return (int)Math.Round(intensityPercent * 15.0 / 100.0, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Encodes <paramref name="state"/> into <paramref name="destination"/>
    /// (at least <see cref="MaxLength"/> bytes) and returns the payload length.
    /// </summary>
    public static int Write(HomeLightState state, Span<byte> destination)
    {
        int length = state.Pattern switch
        {
            HomeLightPattern.Off or HomeLightPattern.Steady => 4,
            HomeLightPattern.BlinkSlow or HomeLightPattern.BlinkFast => 5,
            HomeLightPattern.Breathe => BreatheLength(),
            _ => throw new ArgumentOutOfRangeException(nameof(state), state.Pattern, "Unknown Home light pattern."),
        };

        if (destination.Length < length)
        {
            throw new ArgumentException($"Destination must be at least {length} bytes long.", nameof(destination));
        }

        int intensity = IntensityToNibble(state.IntensityPercent);

        switch (state.Pattern)
        {
            case HomeLightPattern.Off:
                WriteOff(destination);
                break;
            case HomeLightPattern.Steady:
                WriteSteady(destination, intensity);
                break;
            case HomeLightPattern.BlinkSlow:
                WriteBlink(destination, intensity, BlinkSlowBaseDuration, BlinkSlowOnTicks, BlinkSlowOffTicks);
                break;
            case HomeLightPattern.BlinkFast:
                WriteBlink(destination, intensity, BlinkFastBaseDuration, BlinkFastOnTicks, BlinkFastOffTicks);
                break;
            case HomeLightPattern.Breathe:
                WriteBreathe(destination, intensity);
                break;
        }

        return length;
    }

    private static void WriteOff(Span<byte> destination)
    {
        destination[0] = (byte)((0 << 4) | GlobalMiniCycleDuration);
        destination[1] = 0x00;
        destination[2] = 0x00;
        destination[3] = 0x11;
    }

    private static void WriteSteady(Span<byte> destination, int intensity)
    {
        destination[0] = (byte)((0 << 4) | GlobalMiniCycleDuration);
        destination[1] = (byte)((intensity << 4) | RepeatForever);
        // With 0 mini cycles the controller plays mini cycle 1 once and then
        // rests at the start intensity. MC1 must carry the same intensity: a
        // hard-coded 0xF here flashes full brightness for one 175 ms cycle.
        destination[2] = (byte)(intensity << 4);
        destination[3] = 0x11;
    }

    private static void WriteBlink(Span<byte> destination, int intensity, byte baseDuration,
        byte onTicks, byte offTicks)
    {
        // The count nibble is the number of mini cycles directly: 2 = on + off.
        // (1 made the ring stay on with no blink on hardware.)
        destination[0] = (byte)((2 << 4) | baseDuration);
        destination[1] = (byte)((intensity << 4) | RepeatForever);
        destination[2] = (byte)(intensity << 4); // MC1 = intensity, MC2 = off
        destination[3] = onTicks;                // MC1: instant fade, hold ticks
        destination[4] = offTicks;               // MC2: instant fade, hold ticks
    }

    private static int BreatheLength()
        => 2 + (HomeLightChoreography.BreatheFrames.Length / 2) * 3
             + (HomeLightChoreography.BreatheFrames.Length % 2) * 2;

    private static void WriteBreathe(Span<byte> destination, int intensity)
    {
        var frames = HomeLightChoreography.BreatheFrames;
        int count = frames.Length;

        // The mini-cycle count nibble carries the frame count itself; if the
        // firmware treats it as count-1 (libnx), the extra frame is all-zero
        // and harmless.
        destination[0] = (byte)((count << 4) | HomeLightChoreography.BreatheBaseDuration);
        // Start intensity is applied again at the start of every full cycle and
        // must match where the exhale ends (0): otherwise the loop jumps back
        // to full brightness and only the fade-out is visible.
        destination[1] = RepeatForever; // start intensity 0, full cycles = repeat forever

        for (int pair = 0; pair < count / 2; pair++)
        {
            var first = frames[pair * 2];
            var second = frames[pair * 2 + 1];

            int offset = 2 + pair * 3;
            byte levels = (byte)((HomeLightChoreography.ScaleLevel(first.Level, intensity) << 4)
                                 | HomeLightChoreography.ScaleLevel(second.Level, intensity));
            destination[offset] = levels;
            destination[offset + 1] = (byte)((first.Steps << 4) | first.Hold);
            destination[offset + 2] = (byte)((second.Steps << 4) | second.Hold);
        }
    }
}
