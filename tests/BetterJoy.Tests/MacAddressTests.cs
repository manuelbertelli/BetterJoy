using BetterJoy.Network;
using System;
using System.Collections.Generic;
using Xunit;

namespace BetterJoy.Tests;

public class MacAddressTests
{
    private static MacAddress CreateMac(params byte[] bytes)
    {
        MacAddress mac = new();
        for (int i = 0; i < bytes.Length; i++)
        {
            mac[i] = bytes[i];
        }
        return mac;
    }

    [Fact]
    public void ToString_ReturnsTwelveLowercaseHexChars_NoSeparators()
    {
        MacAddress mac = CreateMac(0x00, 0x11, 0x22, 0x33, 0x44, 0x55);

        string result = mac.ToString();

        Assert.Equal("001122334455", result);
        Assert.Equal(12, result.Length);
    }

    [Fact]
    public void ToString_LowercasesHexDigits()
    {
        MacAddress mac = CreateMac(0xAB, 0xCD, 0xEF, 0x01, 0x23, 0x45);

        Assert.Equal("abcdef012345", mac.ToString());
    }

    [Fact]
    public void ToString_ZeroMac_IsAllZeroes()
    {
        MacAddress mac = CreateMac(0x00, 0x00, 0x00, 0x00, 0x00, 0x00);

        Assert.Equal("000000000000", mac.ToString());
    }

    [Fact]
    public void ToString_ContainsNoSeparatorCharacters()
    {
        MacAddress mac = CreateMac(0x12, 0x34, 0x56, 0x78, 0x9A, 0xBC);

        string result = mac.ToString();

        Assert.Equal("123456789abc", result);
        Assert.Equal(12, result.Length);
        Assert.DoesNotContain(":", result);
        Assert.DoesNotContain("-", result);
    }

    [Fact]
    public void Dictionary_UsesMacAddressAsKey_WithoutThrowing()
    {
        var first = CreateMac(0x00, 0x11, 0x22, 0x33, 0x44, 0x55);
        var same = CreateMac(0x00, 0x11, 0x22, 0x33, 0x44, 0x55);
        var different = CreateMac(0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF);
        var dictionary = new Dictionary<MacAddress, int>();

        var exception = Record.Exception(() =>
        {
            dictionary.Add(first, 1);
            dictionary[same] = 2;
            dictionary.Add(different, 3);

            Assert.Equal(2, dictionary.Count);
            Assert.Equal(2, dictionary[first]);
            Assert.Equal(2, dictionary[same]);
            Assert.Equal(3, dictionary[different]);
            Assert.Equal(first.GetHashCode(), same.GetHashCode());
        });

        Assert.Null(exception);
    }
}
