using BetterJoy.Hardware.Calibration;
using BetterJoy.Hardware.Data;
using BetterJoy.Hardware.SubCommand;
using System;

namespace BetterJoy.Controller;

/// <summary>
/// Pure decoding of raw Switch controller input reports into domain values
/// (ADR-005). This is the domain/HID boundary: raw HID bytes in, domain input
/// out — no hidapi, ViGEm or WinForms dependency, so it is unit-testable with
/// hand-built report bytes.
/// </summary>
public static class ControllerReportDecoder
{
    public const int ButtonCount = 20;

    /// <summary>
    /// Decode the button bits of a <see cref="InputReportMode.StandardFull"/> or
    /// <see cref="InputReportMode.SimpleHID"/> report into <paramref name="buttons"/>
    /// (indexed by <see cref="ControllerButton"/>). Mirrors the previous inline
    /// implementation in <c>Joycon.ExtractButtonsValues</c>.
    /// </summary>
    public static void DecodeButtons(
        ReadOnlySpan<byte> reportBuf,
        bool isJoycon,
        bool isLeft,
        Span<bool> buttons)
    {
        if (buttons.Length < ButtonCount)
        {
            throw new ArgumentException($"Expected at least {ButtonCount} button slots.", nameof(buttons));
        }

        byte reportType = reportBuf[0];

        if (reportType == (byte)InputReportMode.StandardFull)
        {
            var offset = isLeft ? 2 : 0;

            buttons[(int)ControllerButton.DpadDown] = (reportBuf[3 + offset] & (isLeft ? 0x01 : 0x04)) != 0;
            buttons[(int)ControllerButton.DpadRight] = (reportBuf[3 + offset] & (isLeft ? 0x04 : 0x08)) != 0;
            buttons[(int)ControllerButton.DpadUp] = (reportBuf[3 + offset] & 0x02) != 0;
            buttons[(int)ControllerButton.DpadLeft] = (reportBuf[3 + offset] & (isLeft ? 0x08 : 0x01)) != 0;
            buttons[(int)ControllerButton.Home] = (reportBuf[4] & 0x10) != 0;
            buttons[(int)ControllerButton.Capture] = (reportBuf[4] & 0x20) != 0;
            buttons[(int)ControllerButton.Minus] = (reportBuf[4] & 0x01) != 0;
            buttons[(int)ControllerButton.Plus] = (reportBuf[4] & 0x02) != 0;
            buttons[(int)ControllerButton.Stick] = (reportBuf[4] & (isLeft ? 0x08 : 0x04)) != 0;
            buttons[(int)ControllerButton.Shoulder1] = (reportBuf[3 + offset] & 0x40) != 0;
            buttons[(int)ControllerButton.Shoulder2] = (reportBuf[3 + offset] & 0x80) != 0;
            buttons[(int)ControllerButton.SR] = (reportBuf[3 + offset] & 0x10) != 0;
            buttons[(int)ControllerButton.SL] = (reportBuf[3 + offset] & 0x20) != 0;

            if (!isJoycon)
            {
                buttons[(int)ControllerButton.B] = (reportBuf[3] & 0x04) != 0;
                buttons[(int)ControllerButton.A] = (reportBuf[3] & 0x08) != 0;
                buttons[(int)ControllerButton.X] = (reportBuf[3] & 0x02) != 0;
                buttons[(int)ControllerButton.Y] = (reportBuf[3] & 0x01) != 0;

                buttons[(int)ControllerButton.Shoulder21] = (reportBuf[3] & 0x40) != 0;
                buttons[(int)ControllerButton.Shoulder22] = (reportBuf[3] & 0x80) != 0;

                buttons[(int)ControllerButton.Stick2] = (reportBuf[4] & 0x04) != 0;
            }
        }
        else if (reportType == (byte)InputReportMode.SimpleHID)
        {
            buttons[(int)ControllerButton.Home] = (reportBuf[2] & 0x10) != 0;
            buttons[(int)ControllerButton.Capture] = (reportBuf[2] & 0x20) != 0;
            buttons[(int)ControllerButton.Minus] = (reportBuf[2] & 0x01) != 0;
            buttons[(int)ControllerButton.Plus] = (reportBuf[2] & 0x02) != 0;
            buttons[(int)ControllerButton.Stick] = (reportBuf[2] & (isLeft ? 0x04 : 0x08)) != 0;

            if (!isJoycon)
            {
                byte stickHat = reportBuf[3];

                buttons[(int)ControllerButton.DpadDown] = stickHat == 0x03 || stickHat == 0x04 || stickHat == 0x05;
                buttons[(int)ControllerButton.DpadRight] = stickHat == 0x01 || stickHat == 0x02 || stickHat == 0x03;
                buttons[(int)ControllerButton.DpadUp] = stickHat == 0x07 || stickHat == 0x00 || stickHat == 0x01;
                buttons[(int)ControllerButton.DpadLeft] = stickHat == 0x05 || stickHat == 0x06 || stickHat == 0x07;

                buttons[(int)ControllerButton.B] = (reportBuf[1] & 0x01) != 0;
                buttons[(int)ControllerButton.A] = (reportBuf[1] & 0x02) != 0;
                buttons[(int)ControllerButton.X] = (reportBuf[1] & 0x08) != 0;
                buttons[(int)ControllerButton.Y] = (reportBuf[1] & 0x04) != 0;

                buttons[(int)ControllerButton.Shoulder1] = (reportBuf[1] & 0x10) != 0;
                buttons[(int)ControllerButton.Shoulder2] = (reportBuf[1] & 0x40) != 0;
                buttons[(int)ControllerButton.Shoulder21] = (reportBuf[1] & 0x20) != 0;
                buttons[(int)ControllerButton.Shoulder22] = (reportBuf[1] & 0x80) != 0;

                buttons[(int)ControllerButton.Stick2] = (reportBuf[2] & 0x08) != 0;
            }
            else
            {
                buttons[(int)ControllerButton.DpadDown] = (reportBuf[1] & (isLeft ? 0x02 : 0x04)) != 0;
                buttons[(int)ControllerButton.DpadRight] = (reportBuf[1] & (isLeft ? 0x08 : 0x01)) != 0;
                buttons[(int)ControllerButton.DpadUp] = (reportBuf[1] & (isLeft ? 0x04 : 0x02)) != 0;
                buttons[(int)ControllerButton.DpadLeft] = (reportBuf[1] & (isLeft ? 0x01 : 0x08)) != 0;

                buttons[(int)ControllerButton.Shoulder1] = (reportBuf[2] & 0x40) != 0;
                buttons[(int)ControllerButton.Shoulder2] = (reportBuf[2] & 0x80) != 0;

                buttons[(int)ControllerButton.SR] = (reportBuf[1] & 0x20) != 0;
                buttons[(int)ControllerButton.SL] = (reportBuf[1] & 0x10) != 0;
            }
        }
        else
        {
            throw new NotImplementedException($"Cannot extract buttons values for report {reportType:X}");
        }
    }

    /// <summary>
    /// Decode the raw (pre-deadzone/range) stick axes of a report into the two
    /// sticks. <paramref name="stick2"/> is only written for a Pro controller;
    /// other types keep the neutral default (their right stick is never parsed).
    /// Mirrors the raw-value half of <c>Joycon.ExtractSticksValues</c>.
    /// </summary>
    public static (TwoAxisUShort Stick1, TwoAxisUShort Stick2) DecodeSticksRaw(
        ReadOnlySpan<byte> reportBuf,
        bool isLeft,
        bool isPro,
        StickLimitsCalibration stickCal)
    {
        var stick1 = default(TwoAxisUShort);
        var stick2 = default(TwoAxisUShort);

        byte reportType = reportBuf[0];

        if (reportType == (byte)InputReportMode.StandardFull)
        {
            var offset = isLeft ? 0 : 3;

            stick1.X = BitWrangler.Lower3NibblesLittleEndian(reportBuf[6 + offset], reportBuf[7 + offset]);
            stick1.Y = BitWrangler.Upper3NibblesLittleEndian(reportBuf[7 + offset], reportBuf[8 + offset]);

            if (isPro)
            {
                stick2.X = BitWrangler.Lower3NibblesLittleEndian(reportBuf[9], reportBuf[10]);
                stick2.Y = BitWrangler.Upper3NibblesLittleEndian(reportBuf[10], reportBuf[11]);
            }
        }
        else if (reportType == (byte)InputReportMode.SimpleHID)
        {
            if (isPro)
            {
                // Scale down to 12 bits to match the calibrations datas precision
                // Invert y axis by substracting from 0xFFFF to match 0x30 reports
                stick1.X = Scale16bitsTo12bits(BitWrangler.EncodeBytesAsWordLittleEndian(reportBuf[4], reportBuf[5]));
                stick1.Y = Scale16bitsTo12bits(BitWrangler.InvertWord(BitWrangler.EncodeBytesAsWordLittleEndian(reportBuf[6], reportBuf[7])));

                stick2.X = Scale16bitsTo12bits(BitWrangler.EncodeBytesAsWordLittleEndian(reportBuf[8], reportBuf[9]));
                stick2.Y = Scale16bitsTo12bits(BitWrangler.InvertWord(BitWrangler.EncodeBytesAsWordLittleEndian(reportBuf[10], reportBuf[11])));
            }
            else
            {
                // Simulate stick data from stick hat data

                int offsetX = 0;
                int offsetY = 0;

                byte stickHat = reportBuf[3];

                // Rotate the stick hat to the correct stick orientation.
                // The following table contains the position of the stick hat for each value
                // Each value on the edges can be easily rotated with a modulo as those are successive increments of 2
                // (1 3 5 7) and (0 2 4 6)
                // ------------------
                // | SL | SYNC | SR |
                // |----------------|
                // | 7  |  0   | 1  |
                // |----------------|
                // | 6  |  8   | 2  |
                // |----------------|
                // | 5  |  4   | 3  |
                // ------------------
                if (stickHat < 0x08) // Some thirdparty controller set it to 0x0F instead of 0x08 when centered
                {
                    var rotation = isLeft ? 0x02 : 0x06;
                    stickHat = (byte)((stickHat + rotation) % 8);
                }

                switch (stickHat)
                {
                    case 0x00: offsetY = stickCal.YMax; break; // top
                    case 0x01: offsetX = stickCal.XMax; offsetY = stickCal.YMax; break; // top right
                    case 0x02: offsetX = stickCal.XMax; break; // right
                    case 0x03: offsetX = stickCal.XMax; offsetY = -stickCal.YMin; break; // bottom right
                    case 0x04: offsetY = -stickCal.YMin; break; // bottom
                    case 0x05: offsetX = -stickCal.XMin; offsetY = -stickCal.YMin; break; // bottom left
                    case 0x06: offsetX = -stickCal.XMin; break; // left
                    case 0x07: offsetX = -stickCal.XMin; offsetY = stickCal.YMax; break; // top left
                    case 0x08: default: break; // center
                }

                stick1.X = (ushort)(stickCal.XCenter + offsetX);
                stick1.Y = (ushort)(stickCal.YCenter + offsetY);
            }
        }
        else
        {
            throw new NotImplementedException($"Cannot extract sticks values for report {reportType:X}");
        }

        return (stick1, stick2);
    }

    private static ushort Scale16bitsTo12bits(ushort value)
    {
        const float Scale16bitsTo12bits = 4095f / 65535f;

        return (ushort)MathF.Round(value * Scale16bitsTo12bits);
    }
}
