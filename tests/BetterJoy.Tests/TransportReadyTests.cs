using BetterJoy.Hardware;
using BetterJoy.Hardware.SubCommand;
using Xunit;

namespace BetterJoy.Tests;

public class TransportReadyTests
{
    [Fact]
    public void IsReadyForSpi_FalseUntilFirstReport()
    {
        var readiness = new TransportReadiness();

        Assert.False(readiness.IsReadyForSpi);

        readiness.ObserveReport((byte)InputReportMode.SimpleHID);
        Assert.False(readiness.IsReadyForSpi);

        readiness.ObserveReport((byte)InputReportMode.StandardFull);
        Assert.True(readiness.IsReadyForSpi);
    }

    [Fact]
    public void ObserveRead_ReadError_DoesNotMarkReady()
    {
        var readiness = new TransportReadiness();

        TransportReadiness.ObserveRead(readiness, readLength: -1, reportType: (byte)InputReportMode.StandardFull);

        Assert.False(readiness.IsReadyForSpi);
    }

    [Fact]
    public void ObserveRead_Timeout_DoesNotMarkReady()
    {
        var readiness = new TransportReadiness();

        TransportReadiness.ObserveRead(readiness, readLength: 0, reportType: (byte)InputReportMode.StandardFull);

        Assert.False(readiness.IsReadyForSpi);
    }

    [Fact]
    public void ObserveRead_StandardFull_MarksReady()
    {
        var readiness = new TransportReadiness();

        TransportReadiness.ObserveRead(readiness, readLength: 49, reportType: (byte)InputReportMode.StandardFull);

        Assert.True(readiness.IsReadyForSpi);
    }
}
