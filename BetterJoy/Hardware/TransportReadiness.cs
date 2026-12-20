using BetterJoy.Hardware.SubCommand;

namespace BetterJoy.Hardware;

public sealed class TransportReadiness
{
    public bool IsReadyForSpi { get; private set; }

    public void ObserveReport(byte reportType)
    {
        if (reportType == (byte)InputReportMode.StandardFull)
        {
            IsReadyForSpi = true;
        }
    }

    // Interprets one HID read result. A read that produced data updates
    // readiness; a timeout (0) or a read error (< 0) is non-fatal — the caller
    // keeps waiting, bounded by its deadline.
    public static void ObserveRead(TransportReadiness readiness, int readLength, byte reportType)
    {
        if (readLength > 0)
        {
            readiness.ObserveReport(reportType);
        }
    }
}
