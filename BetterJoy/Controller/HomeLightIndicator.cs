using BetterJoy.Hardware.SubCommand;
using System;

namespace BetterJoy.Controller;

/// <summary>
/// Home-button LED ring pattern. The pattern runs on the controller itself
/// (subcommand 0x38, "repeat forever"), so the host only sends it when the
/// desired state changes.
/// </summary>
public enum HomeLightPattern
{
    Off,
    Steady,
    BlinkSlow,
    BlinkFast,
    Breathe,
}

/// <summary>Desired Home LED state: the pattern and the intensity of its lit phase.</summary>
public readonly record struct HomeLightState(HomeLightPattern Pattern, int IntensityPercent);

/// <summary>Snapshot of the three config fields the policy depends on.</summary>
public readonly record struct HomeLightSettings(bool Enabled, int IntensityPercent, bool BatteryIndicatorEnabled);

/// <summary>
/// Pure policy: decides which Home LED pattern the battery/charging state
/// calls for. Priority is fixed: off → charging → critical → low → steady.
/// </summary>
public static class HomeLightIndicator
{
    public static HomeLightState Compute(HomeLightSettings settings, BatteryLevel battery, bool charging)
    {
        int intensity = Math.Clamp(settings.IntensityPercent, 0, 100);

        if (!settings.Enabled || intensity == 0)
        {
            return new HomeLightState(HomeLightPattern.Off, 0);
        }

        // The charging bit (report byte 2, bit 4) is the authoritative "still
        // charging" signal: the firmware clears it once the battery is full.
        // The battery level cannot be trusted for this on USB — the controller
        // reports level "Full" (raw 0x09 = Full + charging) the whole time it
        // is host-powered, even while actually charging (Linux hid-nintendo
        // reads battery_charging = bit 4 and capacity = bits 5-7 separately).
        if (charging)
        {
            return new HomeLightState(HomeLightPattern.Breathe, intensity);
        }

        if (settings.BatteryIndicatorEnabled)
        {
            if (battery == BatteryLevel.Critical)
            {
                return new HomeLightState(HomeLightPattern.BlinkFast, intensity);
            }

            if (battery == BatteryLevel.Low)
            {
                return new HomeLightState(HomeLightPattern.BlinkSlow, intensity);
            }
        }

        return new HomeLightState(HomeLightPattern.Steady, intensity);
    }
}
