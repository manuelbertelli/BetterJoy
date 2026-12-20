using BetterJoy.Network.Server;
using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Xunit;

namespace BetterJoy.Tests;

public class UdpServerPacketTests
{
    private static byte[] BuildRequest(uint messageType, byte[]? trailing = null)
    {
        trailing ??= [];
        int payloadLength = 4 + trailing.Length;
        var packet = new byte[16 + payloadLength];
        Encoding.ASCII.GetBytes("DSUC").CopyTo(packet, 0);
        BitConverter.TryWriteBytes(packet.AsSpan(4, 2), (ushort)1001);
        BitConverter.TryWriteBytes(packet.AsSpan(6, 2), (ushort)payloadLength);
        BitConverter.TryWriteBytes(packet.AsSpan(16, 4), messageType);
        trailing.CopyTo(packet, 20);
        UdpUtils.CalculateCrc32(packet, packet.AsSpan(8, 4));
        return packet;
    }

    [Theory]
    [InlineData(20)]
    [InlineData(23)]
    public void ProcessIncoming_ShortListPortsPacket_ReturnsNull_NotThrow(int packetLength)
    {
        const uint dsucListPorts = 0x100001;
        byte[] trailing = new byte[packetLength - 20];
        byte[] packet = BuildRequest(dsucListPorts, trailing);
        var address = new SocketAddress(AddressFamily.InterNetwork);

        UdpServer.PendingReply? result = null;
        var exception = Record.Exception(() => { result = UdpServer.ProcessIncoming(packet, address); });

        Assert.Null(exception);
        Assert.Null(result);
    }
}
