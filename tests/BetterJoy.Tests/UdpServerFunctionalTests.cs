using BetterJoy.Controller;
using BetterJoy.Network.Server;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace BetterJoy.Tests;

public class UdpServerFunctionalTests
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

    [Fact]
    public async Task Start_ThenVersionRequest_GetsResponse()
    {
        var server = new UdpServer(null, new List<Joycon>());

        try
        {
            server.Start(IPAddress.Loopback, 0);

            Assert.True(server.Running);
            int port = server.LocalPort;
            Assert.InRange(port, 1, 65535);

            using var client = new UdpClient(AddressFamily.InterNetwork);
            byte[] request = BuildRequest(0x100000);
            await client.SendAsync(request, request.Length, new IPEndPoint(IPAddress.Loopback, port));

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            UdpReceiveResult received = await client.ReceiveAsync(timeout.Token);
            byte[] response = received.Buffer;

            Assert.True(response.Length >= 24, $"Unexpected response length {response.Length}.");
            Assert.Equal("DSUS", Encoding.ASCII.GetString(response, 0, 4));
            Assert.Equal(0x100000u, BitConverter.ToUInt32(response, 16));
            Assert.Equal((ushort)1001, BitConverter.ToUInt16(response, 20));
        }
        finally
        {
            await server.Stop();
        }
    }
}
