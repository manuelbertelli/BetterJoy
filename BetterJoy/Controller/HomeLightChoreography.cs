using System;

namespace BetterJoy.Controller;

/// <summary>
/// The "style" half of the Home LED feature: the shape of each pattern over
/// time (levels, PWM steps, holds), independent of the 0x38 byte layout.
/// <see cref="HomeLightIndicator"/> picks a pattern; HomeLightPayload packs it.
/// </summary>
public static class HomeLightChoreography
{
    /// <summary>~100 ms per mini-cycle step for the Breathe pattern.</summary>
    public const byte BreatheBaseDuration = 0x08;

    /// <summary>
    /// One mini cycle: target level of 15, PWM transition steps, hold ticks.
    /// The controller only ramps linearly, so the easing is approximated by
    /// chaining segments with different slopes (levels per tick).
    /// </summary>
    public static readonly (byte Level, byte Steps, byte Hold)[] BreatheFrames =
    [
        // Inhale 0 -> 15: 14 ticks (~1.4 s), steeper mid-slope (0.5, 1.0, 1.75, 1.0, 0.5),
        // then hold 1 tick (~0.1 s) at the top.
        (1, 2, 0), (4, 3, 0), (11, 4, 0), (14, 3, 0), (15, 2, 1),
        // Exhale 15 -> 0: 24 ticks (~2.4 s), gentle decay (0.25, 0.67, 1.0, 0.6, 0.33),
        // then hold 2 ticks (~0.2 s) at the bottom.
        (14, 4, 0), (10, 6, 0), (4, 6, 0), (1, 5, 0), (0, 3, 2),
    ];

    /// <summary>Scales a level of 15 to the configured intensity nibble.</summary>
    public static int ScaleLevel(byte level, int intensity)
        => (int)Math.Round(intensity * level / 15.0, MidpointRounding.AwayFromZero);
}
