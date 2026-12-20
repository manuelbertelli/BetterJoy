using BetterJoy.Controller;
using System;

namespace BetterJoy.Controller.Mapping;

/// <summary>
/// Immutable-ish snapshot of the domain state a controller needs to build a
/// virtual-pad output (ADR-005, slice 2). Built by <see cref="Joycon"/> from its
/// private state, then consumed by <see cref="ControllerOutputMapper"/> — the
/// mapper itself has no HID/ViGEm/WinForms dependency.
/// </summary>
public sealed class ControllerMappingSnapshot
{
    /// <summary>20-slot remapped button states, indexed by <see cref="ControllerButton"/>.</summary>
    public bool[] Buttons = [];

    public Stick Stick;
    public Stick Stick2;

    /// <summary>Gyro-analog slider values (left/right), used for trigger output.</summary>
    public byte SliderLeft;
    public byte SliderRight;

    public bool IsN64;
    public bool IsJoycon;
    public bool IsLeft;

    /// <summary>Whether the controller type supports stick parsing.</summary>
    public bool SticksSupported;

    /// <summary>Whether gyro-analog sliders are active.</summary>
    public bool GyroAnalogSliders;

    public bool SwapAB;
    public bool SwapXY;
    public bool MinusToShare;

    /// <summary>Whether this controller is joined to another (or to itself).</summary>
    public bool Joined;

    /// <summary>Whether this controller is joined to itself (single-joycon vertical).</summary>
    public bool JoinedToSelf;

    // The "other" transport's effective flags, used only when Joined && !IsLeft
    // (the right side reads them from the left/main controller).
    public bool OtherSwapAB;
    public bool OtherSwapXY;
    public bool OtherGyroAnalogSliders;
}

/// <summary>
/// Pure translation of decoded controller input into virtual-pad output state
/// (ADR-005, slice 2). Mirrors the previous inline implementation in
/// <c>Joycon.MapToXbox360Input</c> / <c>Joycon.MapToDualShock4Input</c>.
/// </summary>
public static class ControllerOutputMapper
{
    public static OutputControllerXbox360InputState MapToXbox360(ControllerMappingSnapshot s)
    {
        var output = new OutputControllerXbox360InputState();

        var isN64 = s.IsN64;
        var isJoycon = s.IsJoycon;
        var isLeft = s.IsLeft;

        var buttons = s.Buttons;
        var stick = s.Stick;
        var stick2 = s.Stick2;

        var gyroAnalogSliders = s.GyroAnalogSliders;
        var swapAB = s.SwapAB;
        var swapXY = s.SwapXY;

        if (s.Joined && !isLeft)
        {
            gyroAnalogSliders = s.OtherGyroAnalogSliders;
            swapAB = s.OtherSwapAB;
            swapXY = s.OtherSwapXY;
        }

        if (isJoycon)
        {
            if (s.Joined)
            {
                output.A = buttons[(int)(isLeft ? ControllerButton.B : ControllerButton.DpadDown)];
                output.B = buttons[(int)(isLeft ? ControllerButton.A : ControllerButton.DpadRight)];
                output.X = buttons[(int)(isLeft ? ControllerButton.Y : ControllerButton.DpadLeft)];
                output.Y = buttons[(int)(isLeft ? ControllerButton.X : ControllerButton.DpadUp)];

                output.DpadUp = buttons[(int)(isLeft ? ControllerButton.DpadUp : ControllerButton.X)];
                output.DpadDown = buttons[(int)(isLeft ? ControllerButton.DpadDown : ControllerButton.B)];
                output.DpadLeft = buttons[(int)(isLeft ? ControllerButton.DpadLeft : ControllerButton.Y)];
                output.DpadRight = buttons[(int)(isLeft ? ControllerButton.DpadRight : ControllerButton.A)];

                output.Back = buttons[(int)ControllerButton.Minus];
                output.Start = buttons[(int)ControllerButton.Plus];
                output.Guide = buttons[(int)ControllerButton.Home];

                output.ShoulderLeft = buttons[(int)(isLeft ? ControllerButton.Shoulder1 : ControllerButton.Shoulder21)];
                output.ShoulderRight = buttons[(int)(isLeft ? ControllerButton.Shoulder21 : ControllerButton.Shoulder1)];

                output.ThumbStickLeft = buttons[(int)(isLeft ? ControllerButton.Stick : ControllerButton.Stick2)];
                output.ThumbStickRight = buttons[(int)(isLeft ? ControllerButton.Stick2 : ControllerButton.Stick)];
            }
            else
            {
                // single joycon in horizontal
                output.A = buttons[(int)(isLeft ? ControllerButton.DpadLeft : ControllerButton.DpadRight)];
                output.B = buttons[(int)(isLeft ? ControllerButton.DpadDown : ControllerButton.DpadUp)];
                output.X = buttons[(int)(isLeft ? ControllerButton.DpadUp : ControllerButton.DpadDown)];
                output.Y = buttons[(int)(isLeft ? ControllerButton.DpadRight : ControllerButton.DpadLeft)];

                output.Back = buttons[(int)ControllerButton.Minus] | buttons[(int)ControllerButton.Home];
                output.Start = buttons[(int)ControllerButton.Plus] | buttons[(int)ControllerButton.Capture];

                output.ShoulderLeft = buttons[(int)ControllerButton.SL];
                output.ShoulderRight = buttons[(int)ControllerButton.SR];

                output.ThumbStickLeft = buttons[(int)ControllerButton.Stick];
            }
        }
        else if (isN64)
        {
            // Mapping at https://github.com/dekuNukem/Nintendo_Switch_Reverse_Engineering/pull/133/files

            output.A = buttons[(int)ControllerButton.B];
            output.B = buttons[(int)ControllerButton.A];

            output.DpadUp = buttons[(int)ControllerButton.DpadUp];
            output.DpadDown = buttons[(int)ControllerButton.DpadDown];
            output.DpadLeft = buttons[(int)ControllerButton.DpadLeft];
            output.DpadRight = buttons[(int)ControllerButton.DpadRight];

            output.Start = buttons[(int)ControllerButton.Plus];
            output.Guide = buttons[(int)ControllerButton.Home];

            output.ShoulderLeft = buttons[(int)ControllerButton.Shoulder1];
            output.ShoulderRight = buttons[(int)ControllerButton.Shoulder21];
        }
        else
        {
            output.A = buttons[(int)ControllerButton.B];
            output.B = buttons[(int)ControllerButton.A];
            output.Y = buttons[(int)ControllerButton.X];
            output.X = buttons[(int)ControllerButton.Y];

            output.DpadUp = buttons[(int)ControllerButton.DpadUp];
            output.DpadDown = buttons[(int)ControllerButton.DpadDown];
            output.DpadLeft = buttons[(int)ControllerButton.DpadLeft];
            output.DpadRight = buttons[(int)ControllerButton.DpadRight];

            output.Back = buttons[(int)ControllerButton.Minus];
            output.Start = buttons[(int)ControllerButton.Plus];
            output.Guide = buttons[(int)ControllerButton.Home];

            output.ShoulderLeft = buttons[(int)ControllerButton.Shoulder1];
            output.ShoulderRight = buttons[(int)ControllerButton.Shoulder21];

            output.ThumbStickLeft = buttons[(int)ControllerButton.Stick];
            output.ThumbStickRight = buttons[(int)ControllerButton.Stick2];
        }

        if (s.SticksSupported)
        {
            if (isJoycon && !s.Joined)
            {
                output.AxisLeftY = CastStickValue((isLeft ? 1 : -1) * stick.X);
                output.AxisLeftX = CastStickValue((isLeft ? -1 : 1) * stick.Y);
            }
            else if (isN64)
            {
                output.AxisLeftX = CastStickValue(stick.X);
                output.AxisLeftY = CastStickValue(stick.Y);

                // C buttons mapped to right stick
                output.AxisRightX = CastStickValue((buttons[(int)ControllerButton.X] ? -1 : 0) + (buttons[(int)ControllerButton.Minus] ? 1 : 0));
                output.AxisRightY = CastStickValue((buttons[(int)ControllerButton.Shoulder22] ? -1 : 0) + (buttons[(int)ControllerButton.Y] ? 1 : 0));
            }
            else
            {
                output.AxisLeftX = CastStickValue(s.JoinedToSelf && !isLeft ? stick2.X : stick.X);
                output.AxisLeftY = CastStickValue(s.JoinedToSelf && !isLeft ? stick2.Y : stick.Y);

                output.AxisRightX = CastStickValue(s.JoinedToSelf && !isLeft ? stick.X : stick2.X);
                output.AxisRightY = CastStickValue(s.JoinedToSelf && !isLeft ? stick.Y : stick2.Y);
            }
        }

        if (isJoycon && !s.Joined)
        {
            output.TriggerLeft = (byte)(buttons[(int)(isLeft ? ControllerButton.Shoulder2 : ControllerButton.Shoulder1)] ? byte.MaxValue : 0);
            output.TriggerRight = (byte)(buttons[(int)(isLeft ? ControllerButton.Shoulder1 : ControllerButton.Shoulder2)] ? byte.MaxValue : 0);
        }
        else if (isN64)
        {
            output.TriggerLeft = (byte)(buttons[(int)ControllerButton.Shoulder2] ? byte.MaxValue : 0);
            output.TriggerRight = (byte)(buttons[(int)ControllerButton.Stick] ? byte.MaxValue : 0);
        }
        else
        {
            var lval = gyroAnalogSliders ? s.SliderLeft : byte.MaxValue;
            var rval = gyroAnalogSliders ? s.SliderRight : byte.MaxValue;
            output.TriggerLeft = (byte)(buttons[(int)(isLeft ? ControllerButton.Shoulder2 : ControllerButton.Shoulder22)] ? lval : 0);
            output.TriggerRight = (byte)(buttons[(int)(isLeft ? ControllerButton.Shoulder22 : ControllerButton.Shoulder2)] ? rval : 0);
        }

        // Avoid conflicting output
        if (output.DpadUp && output.DpadDown)
        {
            output.DpadUp = false;
            output.DpadDown = false;
        }

        if (output.DpadLeft && output.DpadRight)
        {
            output.DpadLeft = false;
            output.DpadRight = false;
        }

        if (swapAB)
        {
            (output.A, output.B) = (output.B, output.A);
        }

        if (swapXY)
        {
            (output.X, output.Y) = (output.Y, output.X);
        }

        return output;
    }

    public static OutputControllerDualShock4InputState MapToDualShock4(ControllerMappingSnapshot s)
    {
        var output = new OutputControllerDualShock4InputState();

        var isN64 = s.IsN64;
        var isJoycon = s.IsJoycon;
        var isLeft = s.IsLeft;

        var buttons = s.Buttons;
        var stick = s.Stick;
        var stick2 = s.Stick2;

        var gyroAnalogSliders = s.GyroAnalogSliders;
        var swapAB = s.SwapAB;
        var swapXY = s.SwapXY;
        var minusToShare = s.MinusToShare;

        if (s.Joined && !isLeft)
        {
            gyroAnalogSliders = s.OtherGyroAnalogSliders;
            swapAB = s.OtherSwapAB;
            swapXY = s.OtherSwapXY;
        }

        if (isJoycon)
        {
            if (s.Joined)
            {
                output.Cross = buttons[(int)(isLeft ? ControllerButton.B : ControllerButton.DpadDown)];
                output.Circle = buttons[(int)(isLeft ? ControllerButton.A : ControllerButton.DpadRight)];
                output.Square = buttons[(int)(isLeft ? ControllerButton.Y : ControllerButton.DpadLeft)];
                output.Triangle = buttons[(int)(isLeft ? ControllerButton.X : ControllerButton.DpadUp)];

                output.DPad = GetDirection(
                    buttons[(int)(isLeft ? ControllerButton.DpadUp : ControllerButton.X)],
                    buttons[(int)(isLeft ? ControllerButton.DpadDown : ControllerButton.B)],
                    buttons[(int)(isLeft ? ControllerButton.DpadLeft : ControllerButton.Y)],
                    buttons[(int)(isLeft ? ControllerButton.DpadRight : ControllerButton.A)]
                );

                output.Share = minusToShare ? buttons[(int)ControllerButton.Minus] : buttons[(int)ControllerButton.Capture];
                output.Options = buttons[(int)ControllerButton.Plus];
                output.Ps = buttons[(int)ControllerButton.Home];
                output.Touchpad = minusToShare ? buttons[(int)ControllerButton.Capture] : buttons[(int)ControllerButton.Minus];

                output.ShoulderLeft = buttons[(int)(isLeft ? ControllerButton.Shoulder1 : ControllerButton.Shoulder21)];
                output.ShoulderRight = buttons[(int)(isLeft ? ControllerButton.Shoulder21 : ControllerButton.Shoulder1)];

                output.ThumbLeft = buttons[(int)(isLeft ? ControllerButton.Stick : ControllerButton.Stick2)];
                output.ThumbRight = buttons[(int)(isLeft ? ControllerButton.Stick2 : ControllerButton.Stick)];
            }
            else
            {
                // single joycon in horizontal
                output.Cross = buttons[(int)(isLeft ? ControllerButton.DpadLeft : ControllerButton.DpadRight)];
                output.Circle = buttons[(int)(isLeft ? ControllerButton.DpadDown : ControllerButton.DpadUp)];
                output.Square = buttons[(int)(isLeft ? ControllerButton.DpadUp : ControllerButton.DpadDown)];
                output.Triangle = buttons[(int)(isLeft ? ControllerButton.DpadRight : ControllerButton.DpadLeft)];

                output.Ps = buttons[(int)ControllerButton.Minus] | buttons[(int)ControllerButton.Home];
                output.Options = buttons[(int)ControllerButton.Plus] | buttons[(int)ControllerButton.Capture];

                output.ShoulderLeft = buttons[(int)ControllerButton.SL];
                output.ShoulderRight = buttons[(int)ControllerButton.SR];

                output.ThumbLeft = buttons[(int)ControllerButton.Stick];
            }
        }
        else if (isN64)
        {
            output.Cross = buttons[(int)ControllerButton.B];
            output.Circle = buttons[(int)ControllerButton.A];

            output.DPad = GetDirection(
                buttons[(int)ControllerButton.DpadUp],
                buttons[(int)ControllerButton.DpadDown],
                buttons[(int)ControllerButton.DpadLeft],
                buttons[(int)ControllerButton.DpadRight]
            );

            output.Share = buttons[(int)ControllerButton.Capture];
            output.Options = buttons[(int)ControllerButton.Plus];
            output.Ps = buttons[(int)ControllerButton.Home];

            output.ShoulderLeft = buttons[(int)ControllerButton.Shoulder1];
            output.ShoulderRight = buttons[(int)ControllerButton.Shoulder21];
        }
        else
        {
            output.Cross = buttons[(int)ControllerButton.B];
            output.Circle = buttons[(int)ControllerButton.A];
            output.Square = buttons[(int)ControllerButton.Y];
            output.Triangle = buttons[(int)ControllerButton.X];

            output.DPad = GetDirection(
                buttons[(int)ControllerButton.DpadUp],
                buttons[(int)ControllerButton.DpadDown],
                buttons[(int)ControllerButton.DpadLeft],
                buttons[(int)ControllerButton.DpadRight]
            );

            output.Share = minusToShare ? buttons[(int)ControllerButton.Minus] : buttons[(int)ControllerButton.Capture];
            output.Options = buttons[(int)ControllerButton.Plus];
            output.Ps = buttons[(int)ControllerButton.Home];
            output.Touchpad = minusToShare ? buttons[(int)ControllerButton.Capture] : buttons[(int)ControllerButton.Minus];

            output.ShoulderLeft = buttons[(int)ControllerButton.Shoulder1];
            output.ShoulderRight = buttons[(int)ControllerButton.Shoulder21];

            output.ThumbLeft = buttons[(int)ControllerButton.Stick];
            output.ThumbRight = buttons[(int)ControllerButton.Stick2];
        }

        if (s.SticksSupported)
        {
            if (isJoycon && !s.Joined)
            {
                output.ThumbLeftY = CastStickValueByte((isLeft ? 1 : -1) * -stick.X);
                output.ThumbLeftX = CastStickValueByte((isLeft ? 1 : -1) * -stick.Y);

                output.ThumbRightX = CastStickValueByte(0);
                output.ThumbRightY = CastStickValueByte(0);
            }
            else if (isN64)
            {
                output.ThumbLeftX = CastStickValueByte(stick.X);
                output.ThumbLeftY = CastStickValueByte(-stick.Y);

                // C buttons mapped to right stick
                output.ThumbRightX = CastStickValueByte((buttons[(int)ControllerButton.X] ? -1 : 0) + (buttons[(int)ControllerButton.Minus] ? 1 : 0));
                output.ThumbRightY = CastStickValueByte((buttons[(int)ControllerButton.Shoulder22] ? 1 : 0) + (buttons[(int)ControllerButton.Y] ? -1 : 0));
            }
            else
            {
                output.ThumbLeftX = CastStickValueByte(s.JoinedToSelf && !isLeft ? stick2.X : stick.X);
                output.ThumbLeftY = CastStickValueByte(s.JoinedToSelf && !isLeft ? -stick2.Y : -stick.Y);

                output.ThumbRightX = CastStickValueByte(s.JoinedToSelf && !isLeft ? stick.X : stick2.X);
                output.ThumbRightY = CastStickValueByte(s.JoinedToSelf && !isLeft ? -stick.Y : -stick2.Y);
            }
        }

        if (isJoycon && !s.Joined)
        {
            output.TriggerLeftValue = (byte)(buttons[(int)(isLeft ? ControllerButton.Shoulder2 : ControllerButton.Shoulder1)] ? byte.MaxValue : 0);
            output.TriggerRightValue = (byte)(buttons[(int)(isLeft ? ControllerButton.Shoulder1 : ControllerButton.Shoulder2)] ? byte.MaxValue : 0);
        }
        else if (isN64)
        {
            output.TriggerLeftValue = (byte)(buttons[(int)ControllerButton.Shoulder2] ? byte.MaxValue : 0);
            output.TriggerRightValue = (byte)(buttons[(int)ControllerButton.Stick] ? byte.MaxValue : 0);
        }
        else
        {
            var lval = gyroAnalogSliders ? s.SliderLeft : byte.MaxValue;
            var rval = gyroAnalogSliders ? s.SliderRight : byte.MaxValue;
            output.TriggerLeftValue = (byte)(buttons[(int)(isLeft ? ControllerButton.Shoulder2 : ControllerButton.Shoulder22)] ? lval : 0);
            output.TriggerRightValue = (byte)(buttons[(int)(isLeft ? ControllerButton.Shoulder22 : ControllerButton.Shoulder2)] ? rval : 0);
        }

        // Output digital L2 / R2 in addition to analog L2 / R2
        output.TriggerLeft = output.TriggerLeftValue > 0;
        output.TriggerRight = output.TriggerRightValue > 0;

        if (swapAB)
        {
            (output.Cross, output.Circle) = (output.Circle, output.Cross);
        }

        if (swapXY)
        {
            (output.Square, output.Triangle) = (output.Triangle, output.Square);
        }

        return output;
    }

    public static DpadDirection GetDirection(bool up, bool down, bool left, bool right)
    {
        // Avoid conflicting outputs
        if (up && down)
        {
            up = false;
            down = false;
        }

        if (left && right)
        {
            left = false;
            right = false;
        }

        if (up)
        {
            if (left) return DpadDirection.Northwest;
            if (right) return DpadDirection.Northeast;
            return DpadDirection.North;
        }

        if (down)
        {
            if (left) return DpadDirection.Southwest;
            if (right) return DpadDirection.Southeast;
            return DpadDirection.South;
        }

        if (left)
        {
            return DpadDirection.West;
        }

        if (right)
        {
            return DpadDirection.East;
        }

        return DpadDirection.None;
    }

    private static short CastStickValue(float stickValue)
    {
        return (short)MathF.Round(stickValue * (stickValue > 0 ? short.MaxValue : -short.MinValue));
    }

    private static byte CastStickValueByte(float stickValue)
    {
        return (byte)MathF.Round((stickValue + 1.0f) * 0.5F * byte.MaxValue);
    }
}
