using BetterJoy.Controller;
using BetterJoy.Hardware.SubCommand;
using Xunit;

namespace BetterJoy.Tests;

/// <summary>
/// Characterization tests for <see cref="ControllerTransport"/> (ADR-005, slice 3):
/// the Joy-Con HID protocol (subcommand/USB-command framing + ACK reads, SPI reads,
/// rumble-only reports, rumble dedupe) driven by a scripted <see cref="FakeControllerDevice"/>.
/// </summary>
public class ControllerTransportTests
{
    private static (ControllerTransport Transport, FakeControllerDevice Device) Create(bool isUsb = false)
    {
        var device = new FakeControllerDevice();
        var transport = new ControllerTransport(
            device,
            isUsb,
            isUsb ? 64 : 49,
            () => false,
            () => "Device unavailable: test",
            _ => { },
            _ => { });

        return (transport, device);
    }

    private static byte[] SubCommandAck(SubCommandOperation operation, int length = 20)
    {
        var ack = new byte[length];
        ack[0] = 0x21; // subcommand reply code
        ack[14] = (byte)operation;
        return ack;
    }

    [Fact]
    public void Subcommand_Bluetooth_Writes49BytePacket()
    {
        var (transport, device) = Create(isUsb: false);

        transport.Subcommand(SubCommandOperation.SetPlayerLights, [0x01]);

        Assert.Single(device.Writes);
        Assert.Equal(49, device.Writes[0].Length);
        Assert.Equal(0x01, device.Writes[0].Data[0]);          // subcommand report id
        Assert.Equal((byte)SubCommandOperation.SetPlayerLights, device.Writes[0].Data[10]);
        Assert.Equal(0x01, device.Writes[0].Data[11]);          // first argument
    }

    [Fact]
    public void Subcommand_USB_Writes64BytePacket()
    {
        var (transport, device) = Create(isUsb: true);

        transport.Subcommand(SubCommandOperation.SetPlayerLights, [0x01]);

        Assert.Single(device.Writes);
        Assert.Equal(64, device.Writes[0].Length);
    }

    [Fact]
    public void SubcommandWithResponse_ReturnsAck()
    {
        var (transport, device) = Create();
        device.EnqueueRead(SubCommandAck(SubCommandOperation.SetPlayerLights));

        var response = transport.SubcommandWithResponse(SubCommandOperation.SetPlayerLights, [0x01]);

        Assert.NotNull(response);
        Assert.Equal(SubCommandOperation.SetPlayerLights, response.SubCommandOperation);
    }

    [Fact]
    public void SubcommandWithResponse_ReadError_ReturnsNull()
    {
        var (transport, device) = Create();
        device.EnqueueError();

        var response = transport.SubcommandWithResponse(SubCommandOperation.SetPlayerLights, [0x01]);

        Assert.Null(response);
    }

    [Fact]
    public void USBCommand_WritesHeader()
    {
        var (transport, device) = Create();

        transport.USBCommand(0x02);

        Assert.Single(device.Writes);
        Assert.Equal(0x80, device.Writes[0].Data[0]);
        Assert.Equal(0x02, device.Writes[0].Data[1]);
    }

    [Fact]
    public void USBCommandCheck_ReturnsResponseLength()
    {
        var (transport, device) = Create();
        device.EnqueueRead([0x81, 0x02, 0xAA, 0xBB]);

        int length = transport.USBCommandCheck(0x02);

        Assert.Equal(4, length);
    }

    [Fact]
    public void USBCommandCheck_ReadError_ReturnsZero()
    {
        var (transport, device) = Create();
        device.EnqueueError();

        int length = transport.USBCommandCheck(0x02);

        Assert.Equal(0, length);
    }

    [Fact]
    public void ReadSPICheck_ReturnsPageData()
    {
        var (transport, device) = Create();
        var ack = SubCommandAck(SubCommandOperation.SPIFlashRead, length: 42);
        ack[15] = 0x10; // UserStickCalibration.LowAddress
        ack[16] = 0x80; // UserStickCalibration.HighAddress
        for (var i = 20; i < 42; i++)
        {
            ack[i] = (byte)(i - 20 + 1); // payload 1..22
        }

        device.EnqueueRead(ack);

        var ok = true;
        var data = transport.ReadSPICheck(SPIPage.UserStickCalibration, ref ok);

        Assert.True(ok);
        Assert.Equal(22, data.Length);
        Assert.Equal(1, data[0]);
        Assert.Equal(22, data[21]);
    }

    [Fact]
    public void ReadSPICheck_ReadError_SetsOkFalse()
    {
        var (transport, device) = Create();
        // One read error per retry attempt (5) so each attempt fails fast.
        for (var i = 0; i < 5; i++)
        {
            device.EnqueueError();
        }

        var ok = true;
        var data = transport.ReadSPICheck(SPIPage.UserStickCalibration, ref ok);

        Assert.False(ok);
        Assert.Equal(22, data.Length); // returns an empty page-sized buffer
    }

    [Fact]
    public void SendRumbleOnly_WritesRumbleReport()
    {
        var (transport, device) = Create();

        transport.SendRumbleOnly();

        Assert.Single(device.Writes);
        Assert.Equal(0x10, device.Writes[0].Data[0]); // JC_OUTPUT_RUMBLE_ONLY
    }

    [Fact]
    public void RumbleDedupe_TracksChanges()
    {
        var (transport, _) = Create();

        // Fresh transport starts with the stop sequence uncommitted.
        Assert.True(transport.IsRumbleChanged());

        transport.CommitRumble();
        Assert.False(transport.IsRumbleChanged());

        transport.RumbleBuffer[0] = 0xAA;
        Assert.True(transport.IsRumbleChanged());

        transport.StopRumbleInSubcommands();
        Assert.True(transport.IsRumbleChanged()); // stop sequence resets the dedupe
    }
}
