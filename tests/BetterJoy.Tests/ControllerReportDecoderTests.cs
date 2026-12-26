using BetterJoy.Controller;
using BetterJoy.Hardware.Calibration;
using BetterJoy.Hardware.SubCommand;
using Xunit;

namespace BetterJoy.Tests;

/// <summary>
/// Characterization tests for the domain/HID boundary decoder (ADR-005). These
/// lock the byte → button/stick semantics so a future refactor cannot silently
/// change them.
///
/// Test-naming convention (ADR-007): nested classes express the context
/// (decoder method → report mode), and each test method is a short snake_case
/// sentence, so the full name reads like prose in the test explorer:
///
///   ControllerReportDecoderTests.DecodeButtons.StandardFullReport
///       Pro_controller_released_reports_no_buttons
/// </summary>
public class ControllerReportDecoderTests
{
    private const int ReportLength = 49;

    private static byte[] StandardFullReport()
    {
        var report = new byte[ReportLength];
        report[0] = (byte)InputReportMode.StandardFull;
        return report;
    }

    private static byte[] SimpleHidReport()
    {
        var report = new byte[ReportLength];
        report[0] = (byte)InputReportMode.SimpleHID;
        return report;
    }

    private static bool[] DecodeButtonStates(byte[] report, bool isJoycon, bool isLeft)
    {
        var buttons = new bool[ControllerReportDecoder.ButtonCount];
        ControllerReportDecoder.DecodeButtons(report, isJoycon, isLeft, buttons);
        return buttons;
    }

    private static bool IsPressed(bool[] buttons, ControllerButton button) => buttons[(int)button];

    private static StickLimitsCalibration HatCalibration() =>
        new(new ushort[] { 1000, 1000, 2000, 2000, 500, 500 });

    public class DecodeButtons
    {
        public class StandardFullReport
        {
            [Fact]
            public void Pro_controller_released_reports_no_buttons()
            {
                var report = StandardFullReport();

                var buttons = DecodeButtonStates(report, isJoycon: false, isLeft: true);

                Assert.All(buttons, Assert.False);
            }

            [Fact]
            public void Pro_controller_decodes_face_shoulders_and_stick_buttons()
            {
                var report = StandardFullReport();
                // Pro controller: face buttons + shoulders 2 live in byte 3.
                report[3] = 0x01 /*Y*/ | 0x02 /*X*/ | 0x04 /*B*/ | 0x08 /*A*/ | 0x40 /*R2*/ | 0x80 /*L2*/;
                // Byte 4: home/capture/minus/plus/left-stick/right-stick.
                report[4] = 0x10 /*Home*/ | 0x20 /*Capture*/ | 0x01 /*Minus*/ | 0x02 /*Plus*/ | 0x08 /*Stick*/ | 0x04 /*Stick2*/;

                var buttons = DecodeButtonStates(report, isJoycon: false, isLeft: true);

                Assert.True(IsPressed(buttons, ControllerButton.Y));
                Assert.True(IsPressed(buttons, ControllerButton.X));
                Assert.True(IsPressed(buttons, ControllerButton.B));
                Assert.True(IsPressed(buttons, ControllerButton.A));
                Assert.True(IsPressed(buttons, ControllerButton.Shoulder21));
                Assert.True(IsPressed(buttons, ControllerButton.Shoulder22));
                Assert.True(IsPressed(buttons, ControllerButton.Home));
                Assert.True(IsPressed(buttons, ControllerButton.Capture));
                Assert.True(IsPressed(buttons, ControllerButton.Minus));
                Assert.True(IsPressed(buttons, ControllerButton.Plus));
                Assert.True(IsPressed(buttons, ControllerButton.Stick));
                Assert.True(IsPressed(buttons, ControllerButton.Stick2));
            }

            [Fact]
            public void Pro_controller_decodes_dpad_and_shoulder_buttons()
            {
                var report = StandardFullReport();
                // Pro is "left", so the dpad/shoulder group is at byte 5 (offset 2).
                report[5] = 0x01 /*Down*/ | 0x04 /*Right*/ | 0x02 /*Up*/ | 0x08 /*Left*/
                          | 0x10 /*SR*/ | 0x20 /*SL*/ | 0x40 /*L*/ | 0x80 /*ZL*/;

                var buttons = DecodeButtonStates(report, isJoycon: false, isLeft: true);

                Assert.True(IsPressed(buttons, ControllerButton.DpadDown));
                Assert.True(IsPressed(buttons, ControllerButton.DpadRight));
                Assert.True(IsPressed(buttons, ControllerButton.DpadUp));
                Assert.True(IsPressed(buttons, ControllerButton.DpadLeft));
                Assert.True(IsPressed(buttons, ControllerButton.SR));
                Assert.True(IsPressed(buttons, ControllerButton.SL));
                Assert.True(IsPressed(buttons, ControllerButton.Shoulder1));
                Assert.True(IsPressed(buttons, ControllerButton.Shoulder2));
            }

            [Fact]
            public void Joycon_left_never_parses_the_pro_face_buttons()
            {
                var report = StandardFullReport();
                // A joycon never parses the pro face-button bits, even if present.
                report[3] = 0xFF;
                report[5] = 0x01 /*Down*/ | 0x20 /*SL*/ | 0x80 /*ZL*/;

                var buttons = DecodeButtonStates(report, isJoycon: true, isLeft: true);

                Assert.True(IsPressed(buttons, ControllerButton.DpadDown));
                Assert.True(IsPressed(buttons, ControllerButton.SL));
                Assert.True(IsPressed(buttons, ControllerButton.Shoulder2));

                Assert.False(IsPressed(buttons, ControllerButton.A));
                Assert.False(IsPressed(buttons, ControllerButton.B));
                Assert.False(IsPressed(buttons, ControllerButton.X));
                Assert.False(IsPressed(buttons, ControllerButton.Y));
                Assert.False(IsPressed(buttons, ControllerButton.Shoulder21));
                Assert.False(IsPressed(buttons, ControllerButton.Shoulder22));
                Assert.False(IsPressed(buttons, ControllerButton.Stick2));
            }

            [Fact]
            public void Joycon_right_uses_the_right_side_offsets()
            {
                var report = StandardFullReport();
                // Right joycon: offset 0, and the dpad masks are swapped vs left.
                report[3] = 0x04 /*Down*/ | 0x08 /*Right*/ | 0x02 /*Up*/ | 0x01 /*Left*/ | 0x10 /*SR*/ | 0x20 /*SL*/;
                report[4] = 0x04 /*Stick (right)*/ | 0x10 /*Home*/;

                var buttons = DecodeButtonStates(report, isJoycon: true, isLeft: false);

                Assert.True(IsPressed(buttons, ControllerButton.DpadDown));
                Assert.True(IsPressed(buttons, ControllerButton.DpadRight));
                Assert.True(IsPressed(buttons, ControllerButton.DpadUp));
                Assert.True(IsPressed(buttons, ControllerButton.DpadLeft));
                Assert.True(IsPressed(buttons, ControllerButton.SR));
                Assert.True(IsPressed(buttons, ControllerButton.SL));
                Assert.True(IsPressed(buttons, ControllerButton.Stick));
                Assert.True(IsPressed(buttons, ControllerButton.Home));
            }
        }

        public class SimpleHidReport
        {
            [Fact]
            public void Pro_controller_decodes_face_buttons_and_the_stick_hat()
            {
                var report = SimpleHidReport();
                report[1] = 0x01 /*B*/ | 0x02 /*A*/ | 0x08 /*X*/ | 0x04 /*Y*/ | 0x10 /*L*/ | 0x40 /*ZL*/;
                report[2] = 0x10 /*Home*/ | 0x02 /*Plus*/ | 0x08 /*Stick2*/;
                report[3] = 0x00; // stick hat north

                var buttons = DecodeButtonStates(report, isJoycon: false, isLeft: true);

                Assert.True(IsPressed(buttons, ControllerButton.B));
                Assert.True(IsPressed(buttons, ControllerButton.A));
                Assert.True(IsPressed(buttons, ControllerButton.X));
                Assert.True(IsPressed(buttons, ControllerButton.Y));
                Assert.True(IsPressed(buttons, ControllerButton.Shoulder1));
                Assert.True(IsPressed(buttons, ControllerButton.Shoulder2));
                Assert.True(IsPressed(buttons, ControllerButton.Home));
                Assert.True(IsPressed(buttons, ControllerButton.Plus));
                Assert.True(IsPressed(buttons, ControllerButton.Stick2));
                // Hat 0x00 → north (up).
                Assert.True(IsPressed(buttons, ControllerButton.DpadUp));
                Assert.False(IsPressed(buttons, ControllerButton.DpadDown));
                Assert.False(IsPressed(buttons, ControllerButton.DpadLeft));
                Assert.False(IsPressed(buttons, ControllerButton.DpadRight));
            }
        }
    }

    public class DecodeSticksRaw
    {
        public class StandardFullReport
        {
            [Fact]
            public void Pro_sticks_are_split_across_two_12_bit_words()
            {
                var report = StandardFullReport();
                // Left stick: low 12 bits from (7,6), high 12 bits from (8,7).
                report[6] = 0x34;
                report[7] = 0x12;
                report[8] = 0xAB;
                // Right stick: low 12 bits from (10,9), high 12 bits from (11,10).
                report[9] = 0x11;
                report[10] = 0x22;
                report[11] = 0x33;

                var (stick1, stick2) = ControllerReportDecoder.DecodeSticksRaw(report, isLeft: true, isPro: true, stickCal: new StickLimitsCalibration());

                Assert.Equal((ushort)0x234, stick1.X);
                Assert.Equal((ushort)0xAB1, stick1.Y);
                Assert.Equal((ushort)0x211, stick2.X);
                Assert.Equal((ushort)0x332, stick2.Y);
            }

            [Fact]
            public void Joycon_right_has_no_second_stick()
            {
                var report = StandardFullReport();
                // Right joycon: left stick is read at offset 3 (bytes 9..11).
                report[9] = 0x34;
                report[10] = 0x12;
                report[11] = 0xAB;

                var (stick1, stick2) = ControllerReportDecoder.DecodeSticksRaw(report, isLeft: false, isPro: false, stickCal: new StickLimitsCalibration());

                Assert.Equal((ushort)0x234, stick1.X);
                Assert.Equal((ushort)0xAB1, stick1.Y);
                Assert.Equal(default, stick2);
            }
        }

        public class SimpleHidReport
        {
            [Fact]
            public void Pro_stick_values_are_scaled_down_to_12_bits()
            {
                var report = SimpleHidReport();
                // X is read directly (16-bit → 12-bit); Y is read then inverted to match
                // the 0x30 report axis direction.
                report[4] = 0xFF;
                report[5] = 0xFF; // stick1.X = 0xFFFF → 4095
                report[6] = 0x00;
                report[7] = 0x00; // stick1.Y = invert(0x0000) = 0xFFFF → 4095
                report[8] = 0x00;
                report[9] = 0x00; // stick2.X = 0x0000 → 0
                report[10] = 0xFF;
                report[11] = 0xFF; // stick2.Y = invert(0xFFFF) = 0x0000 → 0

                var (stick1, stick2) = ControllerReportDecoder.DecodeSticksRaw(report, isLeft: true, isPro: true, stickCal: new StickLimitsCalibration());

                Assert.Equal((ushort)4095, stick1.X);
                Assert.Equal((ushort)4095, stick1.Y);
                Assert.Equal((ushort)0, stick2.X);
                Assert.Equal((ushort)0, stick2.Y);
            }

            [Fact]
            public void Joycon_left_hat_center_maps_to_stick_center()
            {
                var report = SimpleHidReport();
                report[3] = 0x08; // center (>= 0x08 → no rotation)

                var (stick1, _) = ControllerReportDecoder.DecodeSticksRaw(report, isLeft: true, isPro: false, stickCal: HatCalibration());

                Assert.Equal((ushort)2000, stick1.X);
                Assert.Equal((ushort)2000, stick1.Y);
            }

            [Fact]
            public void Joycon_left_hat_top_rotates_to_the_right()
            {
                var report = SimpleHidReport();
                report[3] = 0x00; // top → rotated (0 + 2) % 8 = 2 → right

                var (stick1, _) = ControllerReportDecoder.DecodeSticksRaw(report, isLeft: true, isPro: false, stickCal: HatCalibration());

                Assert.Equal((ushort)3000, stick1.X); // XCenter + XMax
                Assert.Equal((ushort)2000, stick1.Y);
            }

            [Fact]
            public void Joycon_left_hat_bottom_rotates_to_the_left()
            {
                var report = SimpleHidReport();
                report[3] = 0x04; // bottom → rotated (4 + 2) % 8 = 6 → left

                var (stick1, _) = ControllerReportDecoder.DecodeSticksRaw(report, isLeft: true, isPro: false, stickCal: HatCalibration());

                Assert.Equal((ushort)1500, stick1.X); // XCenter - XMin
                Assert.Equal((ushort)2000, stick1.Y);
            }
        }
    }
}
