using BetterJoy.Hardware.Data;
using System;

namespace BetterJoy.Hardware.Calibration;

public class StickLimitsCalibration
{
    private static readonly ushort[] _defaultCalibration = [2048, 2048, 2048, 2048, 2048, 2048]; // Default stick calibration
    public ushort XMax { get; private set; }
    public ushort YMax { get; private set; }
    public ushort XCenter { get; private set; }
    public ushort YCenter { get; private set; }
    public ushort XMin { get; private set; }
    public ushort YMin { get; private set; }
    private bool? _isLeft;

    public StickLimitsCalibration(bool? isLeft = null)
    {
        InitFromValues(_defaultCalibration, isLeft);
    }

    public StickLimitsCalibration(ReadOnlySpan<ushort> values, bool? isLeft = null)
    {
        InitFromValues(values, isLeft);
    }

    public static StickLimitsCalibration FromRightStickCalibrationBytes(ReadOnlySpan<byte> raw)
    {
        return new StickLimitsCalibration(raw, false);
    }

    public static StickLimitsCalibration FromLeftStickCalibrationBytes(ReadOnlySpan<byte> raw)
    {
        return new StickLimitsCalibration(raw, true);
    }

    private StickLimitsCalibration(ReadOnlySpan<byte> raw, bool isLeft)
    {
        InitFromBytes(raw, isLeft);
    }

    private void InitFromBytes(ReadOnlySpan<byte> raw, bool isLeft)
    {
        if (raw.Length != 9)
        {
            throw new ArgumentException($"{nameof(StickLimitsCalibration)} expects 9 bytes, got {raw.Length}.");
        }

        // Decode 6 x 12-bit values from the 9 bytes (pairs (0,1),(1,2),(3,4),(4,5),(6,7),(7,8)).
        // Reference: dekuNukem/Nintendo_Switch_Reverse_Engineering, spi_flash_notes.md.
        ushort s0 = BitWrangler.Lower3NibblesLittleEndian(raw[0], raw[1]);
        ushort s1 = BitWrangler.Upper3NibblesLittleEndian(raw[1], raw[2]);
        ushort s2 = BitWrangler.Lower3NibblesLittleEndian(raw[3], raw[4]);
        ushort s3 = BitWrangler.Upper3NibblesLittleEndian(raw[4], raw[5]);
        ushort s4 = BitWrangler.Lower3NibblesLittleEndian(raw[6], raw[7]);
        ushort s5 = BitWrangler.Upper3NibblesLittleEndian(raw[7], raw[8]);

        // Values are offsets from the stick center (the mapper divides by them).
        // Left slot layout:  [X max-offset, Y max-offset, X center, Y center, X min-offset, Y min-offset]
        // Right slot layout: [X center, Y center, X min-offset, Y min-offset, X max-offset, Y max-offset]
        if (isLeft)
        {
            InitFromValues([s0, s1, s2, s3, s4, s5], isLeft);
        }
        else
        {
            InitFromValues([s4, s5, s0, s1, s2, s3], isLeft);
        }
    }

    private void InitFromValues(ReadOnlySpan<ushort> values, bool? isLeft)
    {
        if (values.Length != 6)
        {
            throw new ArgumentException($"{nameof(StickLimitsCalibration)} expects 6 values, got {values.Length}.");
        }

#pragma warning disable IDE0055 // Disable formatting
        _isLeft = isLeft;
        XMax    = values[0];
        YMax    = values[1];
        XCenter = values[2];
        YCenter = values[3];
        XMin    = values[4];
        YMin    = values[5];
#pragma warning restore IDE0055
    }

    public override string ToString()
    {
        string name = _isLeft == null ? "S" : _isLeft.Value ? "Left s" : "Right s";
        return $"{name}tick calibration data: (XMin: {XMin:D}, XCenter: {XCenter:D}, XMax: {XMax:D}, YMin: {YMin:D}, YCenter: {YCenter:D}, YMax: {YMax:D})";
    }
}
