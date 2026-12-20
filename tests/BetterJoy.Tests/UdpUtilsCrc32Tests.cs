using BetterJoy.Network.Server;
using System;
using System.Text;
using Xunit;

namespace BetterJoy.Tests;

public class UdpUtilsCrc32Tests
{
    [Fact]
    public void CalculateCrc32_StandardCheckString_MatchesIeeeCrc32()
    {
        byte[] data = Encoding.ASCII.GetBytes("123456789");

        Assert.Equal(0xCBF43926u, UdpUtils.CalculateCrc32(data));
    }

    [Fact]
    public void CalculateCrc32_EmptyInput_IsZero()
    {
        Assert.Equal(0x00000000u, UdpUtils.CalculateCrc32([]));
    }

    [Fact]
    public void CalculateCrc32_QuickBrownFox_MatchesKnownVector()
    {
        byte[] data = Encoding.ASCII.GetBytes("The quick brown fox jumps over the lazy dog");

        Assert.Equal(0x414FA339u, UdpUtils.CalculateCrc32(data));
    }

    [Fact]
    public void CalculateCrc32_SpanOverload_WritesFourLittleEndianBytes()
    {
        byte[] data = Encoding.ASCII.GetBytes("123456789");
        byte[] crc = new byte[4];

        int written = UdpUtils.CalculateCrc32(data, crc);

        Assert.Equal(4, written);
        Assert.Equal(0xCBF43926u, BitConverter.ToUInt32(crc));
    }
}
