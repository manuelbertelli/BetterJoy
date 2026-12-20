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
    /// <summary>20-slot remapped button states, indexed by <see cref="Joycon.Button"/>.</summary>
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
                output.A = buttons[(int)(isLeft ? Joycon.Button.B : Joycon.Button.DpadDown)];
                output.B = buttons[(int)(isLeft ? Joycon.Button.A : Joycon.Button.DpadRight)];
                output.X = buttons[(int)(isLeft ? Joycon.Button.Y : Joycon.Button.DpadLeft)];
                output.Y = buttons[(int)(isLeft ? Joycon.Button.X : Joycon.Button.DpadUp)];

                output.DpadUp = buttons[(int)(isLeft ? Joycon.Button.DpadUp : Joycon.Button.X)];
                output.DpadDown = buttons[(int)(isLeft ? Joycon.Button.DpadDown : Joycon.Button.B)];
                output.DpadLeft = buttons[(int)(isLeft ? Joycon.Button.DpadLeft : Joycon.Button.Y)];
                output.DpadRight = buttons[(int)(isLeft ? Joycon.Button.DpadRight : Joycon.Button.A)];

                output.Back = buttons[(int)Joycon.Button.Minus];
                output.Start = buttons[(int)Joycon.Button.Plus];
                output.Guide = buttons[(int)Joycon.Button.Home];

                output.ShoulderLeft = buttons[(int)(isLeft ? Joycon.Button.Shoulder1 : Joycon.Button.Shoulder21)];
                output.ShoulderRight = buttons[(int)(isLeft ? Joycon.Button.Shoulder21 : Joycon.Button.Shoulder1)];

                output.ThumbStickLeft = buttons[(int)(isLeft ? Joycon.Button.Stick : Joycon.Button.Stick2)];
                output.ThumbStickRight = buttons[(int)(isLeft ? Joycon.Button.Stick2 : Joycon.Button.Stick)];
            }
            else
            {
                // single joycon in horizontal
                output.A = buttons[(int)(isLeft ? Joycon.Button.DpadLeft : Joycon.Button.DpadRight)];
                output.B = buttons[(int)(isLeft ? Joycon.Button.DpadDown : Joycon.Button.DpadUp)];
                output.X = buttons[(int)(isLeft ? Joycon.Button.DpadUp : Joycon.Button.DpadDown)];
                output.Y = buttons[(int)(isLeft ? Joycon.Button.DpadRight : Joycon.Button.DpadLeft)];

                output.Back = buttons[(int)Joycon.Button.Minus] | buttons[(int)Joycon.Button.Home];
                output.Start = buttons[(int)Joycon.Button.Plus] | buttons[(int)Joycon.Button.Capture];

                output.ShoulderLeft = buttons[(int)Joycon.Button.SL];
                output.ShoulderRight = buttons[(int)Joycon.Button.SR];

                output.ThumbStickLeft = buttons[(int)Joycon.Button.Stick];
            }
        }
        else if (isN64)
        {
            // Mapping at https://github.com/dekuNukem/Nintendo_Switch_Reverse_Engineering/pull/133/files

            output.A = buttons[(int)Joycon.Button.B];
            output.B = buttons[(int)Joycon.Button.A];

            output.DpadUp = buttons[(int)Joycon.Button.DpadUp];
            output.DpadDown = buttons[(int)Joycon.Button.DpadDown];
            output.DpadLeft = buttons[(int)Joycon.Button.DpadLeft];
            output.DpadRight = buttons[(int)Joycon.Button.DpadRight];

            output.Start = buttons[(int)Joycon.Button.Plus];
            output.Guide = buttons[(int)Joycon.Button.Home];

            output.ShoulderLeft = buttons[(int)Joycon.Button.Shoulder1];
            output.ShoulderRight = buttons[(int)Joycon.Button.Shoulder21];
        }
        else
        {
            output.A = buttons[(int)Joycon.Button.B];
            output.B = buttons[(int)Joycon.Button.A];
            output.Y = buttons[(int)Joycon.Button.X];
            output.X = buttons[(int)Joycon.Button.Y];

            output.DpadUp = buttons[(int)Joycon.Button.DpadUp];
            output.DpadDown = buttons[(int)Joycon.Button.DpadDown];
            output.DpadLeft = buttons[(int)Joycon.Button.DpadLeft];
            output.DpadRight = buttons[(int)Joycon.Button.DpadRight];

            output.Back = buttons[(int)Joycon.Button.Minus];
            output.Start = buttons[(int)Joycon.Button.Plus];
            output.Guide = buttons[(int)Joycon.Button.Home];

            output.ShoulderLeft = buttons[(int)Joycon.Button.Shoulder1];
            output.ShoulderRight = buttons[(int)Joycon.Button.Shoulder21];

            output.ThumbStickLeft = buttons[(int)Joycon.Button.Stick];
            output.ThumbStickRight = buttons[(int)Joycon.Button.Stick2];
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
                output.AxisRightX = CastStickValue((buttons[(int)Joycon.Button.X] ? -1 : 0) + (buttons[(int)Joycon.Button.Minus] ? 1 : 0));
                output.AxisRightY = CastStickValue((buttons[(int)Joycon.Button.Shoulder22] ? -1 : 0) + (buttons[(int)Joycon.Button.Y] ? 1 : 0));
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
            output.TriggerLeft = (byte)(buttons[(int)(isLeft ? Joycon.Button.Shoulder2 : Joycon.Button.Shoulder1)] ? byte.MaxValue : 0);
            output.TriggerRight = (byte)(buttons[(int)(isLeft ? Joycon.Button.Shoulder1 : Joycon.Button.Shoulder2)] ? byte.MaxValue : 0);
        }
        else if (isN64)
        {
            output.TriggerLeft = (byte)(buttons[(int)Joycon.Button.Shoulder2] ? byte.MaxValue : 0);
            output.TriggerRight = (byte)(buttons[(int)Joycon.Button.Stick] ? byte.MaxValue : 0);
        }
        else
        {
            var lval = gyroAnalogSliders ? s.SliderLeft : byte.MaxValue;
            var rval = gyroAnalogSliders ? s.SliderRight : byte.MaxValue;
            output.TriggerLeft = (byte)(buttons[(int)(isLeft ? Joycon.Button.Shoulder2 : Joycon.Button.Shoulder22)] ? lval : 0);
            output.TriggerRight = (byte)(buttons[(int)(isLeft ? Joycon.Button.Shoulder22 : Joycon.Button.Shoulder2)] ? rval : 0);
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
                output.Cross = buttons[(int)(isLeft ? Joycon.Button.B : Joycon.Button.DpadDown)];
                output.Circle = buttons[(int)(isLeft ? Joycon.Button.A : Joycon.Button.DpadRight)];
                output.Square = buttons[(int)(isLeft ? Joycon.Button.Y : Joycon.Button.DpadLeft)];
                output.Triangle = buttons[(int)(isLeft ? Joycon.Button.X : Joycon.Button.DpadUp)];

                output.DPad = GetDirection(
                    buttons[(int)(isLeft ? Joycon.Button.DpadUp : Joycon.Button.X)],
                    buttons[(int)(isLeft ? Joycon.Button.DpadDown : Joycon.Button.B)],
                    buttons[(int)(isLeft ? Joycon.Button.DpadLeft : Joycon.Button.Y)],
                    buttons[(int)(isLeft ? Joycon.Button.DpadRight : Joycon.Button.A)]
                );

                output.Share = minusToShare ? buttons[(int)Joycon.Button.Minus] : buttons[(int)Joycon.Button.Capture];
                output.Options = buttons[(int)Joycon.Button.Plus];
                output.Ps = buttons[(int)Joycon.Button.Home];
                output.Touchpad = minusToShare ? buttons[(int)Joycon.Button.Capture] : buttons[(int)Joycon.Button.Minus];

                output.ShoulderLeft = buttons[(int)(isLeft ? Joycon.Button.Shoulder1 : Joycon.Button.Shoulder21)];
                output.ShoulderRight = buttons[(int)(isLeft ? Joycon.Button.Shoulder21 : Joycon.Button.Shoulder1)];

                output.ThumbLeft = buttons[(int)(isLeft ? Joycon.Button.Stick : Joycon.Button.Stick2)];
                output.ThumbRight = buttons[(int)(isLeft ? Joycon.Button.Stick2 : Joycon.Button.Stick)];
            }
            else
            {
                // single joycon in horizontal
                output.Cross = buttons[(int)(isLeft ? Joycon.Button.DpadLeft : Joycon.Button.DpadRight)];
                output.Circle = buttons[(int)(isLeft ? Joycon.Button.DpadDown : Joycon.Button.DpadUp)];
                output.Square = buttons[(int)(isLeft ? Joycon.Button.DpadUp : Joycon.Button.DpadDown)];
                output.Triangle = buttons[(int)(isLeft ? Joycon.Button.DpadRight : Joycon.Button.DpadLeft)];

                output.Ps = buttons[(int)Joycon.Button.Minus] | buttons[(int)Joycon.Button.Home];
                output.Options = buttons[(int)Joycon.Button.Plus] | buttons[(int)Joycon.Button.Capture];

                output.ShoulderLeft = buttons[(int)Joycon.Button.SL];
                output.ShoulderRight = buttons[(int)Joycon.Button.SR];

                output.ThumbLeft = buttons[(int)Joycon.Button.Stick];
            }
        }
        else if (isN64)
        {
            output.Cross = buttons[(int)Joycon.Button.B];
            output.Circle = buttons[(int)Joycon.Button.A];

            output.DPad = GetDirection(
                buttons[(int)Joycon.Button.DpadUp],
                buttons[(int)Joycon.Button.DpadDown],
                buttons[(int)Joycon.Button.DpadLeft],
                buttons[(int)Joycon.Button.DpadRight]
            );

            output.Share = buttons[(int)Joycon.Button.Capture];
            output.Options = buttons[(int)Joycon.Button.Plus];
            output.Ps = buttons[(int)Joycon.Button.Home];

            output.ShoulderLeft = buttons[(int)Joycon.Button.Shoulder1];
            output.ShoulderRight = buttons[(int)Joycon.Button.Shoulder21];
        }
        else
        {
            output.Cross = buttons[(int)Joycon.Button.B];
            output.Circle = buttons[(int)Joycon.Button.A];
            output.Square = buttons[(int)Joycon.Button.Y];
            output.Triangle = buttons[(int)Joycon.Button.X];

            output.DPad = GetDirection(
                buttons[(int)Joycon.Button.DpadUp],
                buttons[(int)Joycon.Button.DpadDown],
                buttons[(int)Joycon.Button.DpadLeft],
                buttons[(int)Joycon.Button.DpadRight]
            );

            output.Share = minusToShare ? buttons[(int)Joycon.Button.Minus] : buttons[(int)Joycon.Button.Capture];
            output.Options = buttons[(int)Joycon.Button.Plus];
            output.Ps = buttons[(int)Joycon.Button.Home];
            output.Touchpad = minusToShare ? buttons[(int)Joycon.Button.Capture] : buttons[(int)Joycon.Button.Minus];

            output.ShoulderLeft = buttons[(int)Joycon.Button.Shoulder1];
            output.ShoulderRight = buttons[(int)Joycon.Button.Shoulder21];

            output.ThumbLeft = buttons[(int)Joycon.Button.Stick];
            output.ThumbRight = buttons[(int)Joycon.Button.Stick2];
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
                output.ThumbRightX = CastStickValueByte((buttons[(int)Joycon.Button.X] ? -1 : 0) + (buttons[(int)Joycon.Button.Minus] ? 1 : 0));
                output.ThumbRightY = CastStickValueByte((buttons[(int)Joycon.Button.Shoulder22] ? 1 : 0) + (buttons[(int)Joycon.Button.Y] ? -1 : 0));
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
            output.TriggerLeftValue = (byte)(buttons[(int)(isLeft ? Joycon.Button.Shoulder2 : Joycon.Button.Shoulder1)] ? byte.MaxValue : 0);
            output.TriggerRightValue = (byte)(buttons[(int)(isLeft ? Joycon.Button.Shoulder1 : Joycon.Button.Shoulder2)] ? byte.MaxValue : 0);
        }
        else if (isN64)
        {
            output.TriggerLeftValue = (byte)(buttons[(int)Joycon.Button.Shoulder2] ? byte.MaxValue : 0);
            output.TriggerRightValue = (byte)(buttons[(int)Joycon.Button.Stick] ? byte.MaxValue : 0);
        }
        else
        {
            var lval = gyroAnalogSliders ? s.SliderLeft : byte.MaxValue;
            var rval = gyroAnalogSliders ? s.SliderRight : byte.MaxValue;
            output.TriggerLeftValue = (byte)(buttons[(int)(isLeft ? Joycon.Button.Shoulder2 : Joycon.Button.Shoulder22)] ? lval : 0);
            output.TriggerRightValue = (byte)(buttons[(int)(isLeft ? Joycon.Button.Shoulder22 : Joycon.Button.Shoulder2)] ? rval : 0);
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
